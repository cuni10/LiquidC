using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using LiquidC.Windows.Core.Models;

namespace LiquidC.Windows.Core.Services;

/// <summary>
/// Motor de sincronización Cloud Firestore v3 (Windows 11 ↔ iOS 26):
/// - Versioned Delta Sync: lee únicamente 1 documento (users/{uid}/config/main) cada 8 s en primer plano
///   (60 s en segundo plano) para detectar cambios en toggles, categorías, íconos, orden, actividades y barra lateral.
/// - Atomicidad en documents:commit: agrupa mutaciones + incremento de revisión (*Rev) en 1 solo POST sin conflicto
///   de fieldPath repetidos en un mismo Write.
/// - Colas persistentes en disco (_pendingToggles + offline_mutations.json) y backoff independiente entre Reads y Writes.
/// </summary>
public sealed class ResilientFirestoreWatcher : IDisposable
{
    private readonly LocalCacheStore _cacheStore;
    private readonly FirebaseAuthRestService _authService;
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private readonly ConcurrentDictionary<string, PendingToggleEntry> _pendingToggles = new();
    private long _mutationEpoch;
    private int _inFlightWrites;
    private volatile bool _isWindowActive = true;

    private DateTime _lastLocalMutationUtc = DateTime.MinValue;
    private DateTime _lastDeltaCheckUtc = DateTime.MinValue;
    private DateTime _lastLegacyLogPullUtc = DateTime.MinValue;
    private DateTime _lastLegacyMetaPullUtc = DateTime.MinValue;
    private DateTime _readBackoffUntilUtc = DateTime.MinValue;
    private DateTime _writeBackoffUntilUtc = DateTime.MinValue;
    private CancellationTokenSource? _debounceCts;

    private LocalDeviceSettings _settings = new();
    private PeriodicTimer? _pollTimer;
    private CancellationTokenSource? _cts;
    private readonly string _diagLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LiquidC",
        "sync_diag.log");

    public event Action<LocalCacheSnapshot, long>? RemoteSnapshotUpdated;
    public event Action<bool, string>? SyncTelemetryChanged;

    public long CurrentMutationEpoch => Interlocked.Read(ref _mutationEpoch);
    public bool HasPendingToggles => !_pendingToggles.IsEmpty;

    public ResilientFirestoreWatcher(LocalCacheStore cacheStore, FirebaseAuthRestService authService)
    {
        _cacheStore = cacheStore;
        _authService = authService;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
    }

    public void SetWindowActive(bool isActive) => _isWindowActive = isActive;

    public async Task StartAuthenticatedSyncAsync(LocalDeviceSettings settings)
    {
        _settings = settings;
        if (!_authService.IsAuthenticated || string.IsNullOrEmpty(_authService.CurrentUid))
        {
            NotifyTelemetry(false, "Offline");
            return;
        }

        List<PendingToggleEntry> savedPending = await _cacheStore.LoadPendingTogglesAsync();
        if (savedPending.Count > 0)
        {
            long maxEpoch = savedPending.Max(p => p.Epoch);
            if (maxEpoch > _mutationEpoch)
            {
                Interlocked.Exchange(ref _mutationEpoch, maxEpoch);
            }
            foreach (PendingToggleEntry entry in savedPending)
            {
                string key = $"{entry.YearMonth}:{entry.DayKey}:{entry.ActivityId}";
                _pendingToggles[key] = entry;
            }
        }

        await FlushCoalescedTogglesAsync();
        await FlushStructuralMutationsAsync();
        await PullRemoteChangesAsync(seedIfEmpty: true, ignoreCooldown: true);
        StartWatchdogPollingLoop();
    }

    public void StopSync()
    {
        _debounceCts?.Cancel();
        _cts?.Cancel();
        _pollTimer?.Dispose();
        _pollTimer = null;
        _pendingToggles.Clear();
        _readBackoffUntilUtc = DateTime.MinValue;
        _writeBackoffUntilUtc = DateTime.MinValue;
        NotifyTelemetry(false, "Offline");
    }

    public void RegisterRapidToggle(string yearMonth, string dayKey, string activityId, bool isCompleted)
    {
        long newEpoch = Interlocked.Increment(ref _mutationEpoch);
        _lastLocalMutationUtc = DateTime.UtcNow;

        string compositeKey = $"{yearMonth}:{dayKey}:{activityId}";
        _pendingToggles[compositeKey] = new PendingToggleEntry
        {
            YearMonth = yearMonth,
            DayKey = dayKey,
            ActivityId = activityId,
            IsCompleted = isCompleted,
            Epoch = newEpoch
        };

        var persistedSnapshot = _pendingToggles.Values.ToList();
        _ = Task.Run(() => _cacheStore.SavePendingTogglesAsync(persistedSnapshot));

        _debounceCts?.Cancel();
        var cts = new CancellationTokenSource();
        _debounceCts = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(350, cts.Token);
                await FlushCoalescedTogglesAsync();
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    public async Task EnqueueAndFlushMutationAsync(OfflineMutation mutation)
    {
        Interlocked.Increment(ref _mutationEpoch);
        _lastLocalMutationUtc = DateTime.UtcNow;

        await _cacheStore.EnqueueMutationAsync(mutation);
        _ = Task.Run(FlushStructuralMutationsAsync);
    }

    public async Task OnWindowActivatedSyncAsync()
    {
        if (!_authService.IsAuthenticated)
        {
            return;
        }

        await FlushCoalescedTogglesAsync();
        await FlushStructuralMutationsAsync();

        if (DateTime.UtcNow < _readBackoffUntilUtc || (DateTime.UtcNow - _lastDeltaCheckUtc).TotalSeconds < 1.5)
        {
            return;
        }

        await CheckRemoteDeltaAsync();
    }

    public async Task ForceSyncNowAsync()
    {
        if (!_authService.IsAuthenticated) return;
        _readBackoffUntilUtc = DateTime.MinValue;
        _writeBackoffUntilUtc = DateTime.MinValue;
        await FlushCoalescedTogglesAsync();
        await FlushStructuralMutationsAsync();
        await PullRemoteChangesAsync(seedIfEmpty: true, ignoreCooldown: true);
    }

    private async Task FlushCoalescedTogglesAsync()
    {
        if (_pendingToggles.IsEmpty || DateTime.UtcNow < _writeBackoffUntilUtc) return;

        Interlocked.Increment(ref _inFlightWrites);
        await _syncLock.WaitAsync();
        try
        {
            string? token = await _authService.GetValidIdTokenAsync(_settings, _cacheStore);
            string? uid = _authService.CurrentUid;
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(uid))
            {
                NotifyTelemetry(false, "Offline");
                return;
            }

            var batchEntries = _pendingToggles.ToArray();
            if (batchEntries.Length == 0) return;

            string projectId = FirebaseAuthRestService.DefaultProjectId;
            string baseDocs = $"projects/{projectId}/databases/(default)/documents/users/{uid}";
            string commitUrl = $"https://firestore.googleapis.com/v1/projects/{projectId}/databases/(default)/documents:commit";
            string newLogsRev = GenerateRevisionStamp();
            string nowIso = DateTime.UtcNow.ToString("O");

            var writes = new List<object>();

            foreach (var monthGroup in batchEntries.GroupBy(kvp => kvp.Value.YearMonth))
            {
                string ym = monthGroup.Key;
                string logDocId = $"logs_{ym.Replace('-', '_')}";
                string logDocName = $"{baseDocs}/activity_logs/{logDocId}";

                var primaryTransforms = new List<object>();
                var overflowTransforms = new List<object>();

                foreach (var dayGroup in monthGroup.GroupBy(x => x.Value.DayKey))
                {
                    string dayKey = dayGroup.Key;
                    string fieldPath = $"days.`{dayKey}`";
                    string[] toAdd = dayGroup.Where(x => x.Value.IsCompleted).Select(x => x.Value.ActivityId).Distinct().ToArray();
                    string[] toRemove = dayGroup.Where(x => !x.Value.IsCompleted).Select(x => x.Value.ActivityId).Distinct().ToArray();

                    if (toAdd.Length > 0)
                    {
                        primaryTransforms.Add(new Dictionary<string, object>
                        {
                            ["fieldPath"] = fieldPath,
                            ["appendMissingElements"] = new
                            {
                                values = toAdd.Select(id => new { stringValue = id }).ToArray()
                            }
                        });
                    }

                    if (toRemove.Length > 0)
                    {
                        var removeTransform = new Dictionary<string, object>
                        {
                            ["fieldPath"] = fieldPath,
                            ["removeAllFromArray"] = new
                            {
                                values = toRemove.Select(id => new { stringValue = id }).ToArray()
                            }
                        };

                        // Firestore prohíbe dos FieldTransform con el mismo fieldPath dentro del mismo Write
                        if (toAdd.Length > 0)
                        {
                            overflowTransforms.Add(removeTransform);
                        }
                        else
                        {
                            primaryTransforms.Add(removeTransform);
                        }
                    }
                }

                if (primaryTransforms.Count > 0)
                {
                    writes.Add(new
                    {
                        update = new
                        {
                            name = logDocName,
                            fields = new Dictionary<string, object>
                            {
                                ["yearMonth"] = new { stringValue = ym },
                                ["lastModifiedBy"] = new { stringValue = "PC" },
                                ["updatedAt"] = new { stringValue = nowIso }
                            }
                        },
                        updateMask = new
                        {
                            fieldPaths = new[] { "yearMonth", "lastModifiedBy", "updatedAt" }
                        },
                        updateTransforms = primaryTransforms
                    });
                }

                if (overflowTransforms.Count > 0)
                {
                    writes.Add(new
                    {
                        transform = new
                        {
                            document = logDocName,
                            fieldTransforms = overflowTransforms
                        }
                    });
                }
            }

            if (writes.Count == 0)
            {
                return;
            }

            writes.Add(new
            {
                update = new
                {
                    name = $"{baseDocs}/config/main",
                    fields = new Dictionary<string, object>
                    {
                        ["logsRev"] = new { stringValue = newLogsRev },
                        ["lastModifiedBy"] = new { stringValue = "PC" },
                        ["updatedAt"] = new { stringValue = nowIso }
                    }
                },
                updateMask = new
                {
                    fieldPaths = new[] { "logsRev", "lastModifiedBy", "updatedAt" }
                }
            });

            var sw = Stopwatch.StartNew();
            await SendPostJsonAsync(commitUrl, token, new { writes });
            sw.Stop();
            _lastLocalMutationUtc = DateTime.UtcNow;

            foreach (var kvp in batchEntries)
            {
                if (_pendingToggles.TryGetValue(kvp.Key, out var current) && current.Epoch == kvp.Value.Epoch)
                {
                    _pendingToggles.TryRemove(kvp.Key, out _);
                }
            }
            await _cacheStore.SavePendingTogglesAsync(_pendingToggles.Values);

            var snapshot = await _cacheStore.LoadSnapshotAsync();
            snapshot.Config.LogsRev = newLogsRev;
            snapshot.SyncedLogsRev = newLogsRev;
            await _cacheStore.SaveSnapshotAsync(snapshot);

            NotifyTelemetry(true, $"PC · {sw.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            LogDiag($"FlushCoalescedTogglesAsync error: {ex.Message}");
            NotifyTelemetry(false, "Offline");
        }
        finally
        {
            _syncLock.Release();
            Interlocked.Decrement(ref _inFlightWrites);
        }
    }

    public async Task FlushStructuralMutationsAsync()
    {
        if (DateTime.UtcNow < _writeBackoffUntilUtc) return;

        Interlocked.Increment(ref _inFlightWrites);
        await _syncLock.WaitAsync();
        try
        {
            List<OfflineMutation> queue = await _cacheStore.LoadMutationsAsync();
            if (queue.Count == 0) return;

            string? token = await _authService.GetValidIdTokenAsync(_settings, _cacheStore);
            string? uid = _authService.CurrentUid;
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(uid))
            {
                return;
            }

            string projectId = FirebaseAuthRestService.DefaultProjectId;
            string baseDocs = $"projects/{projectId}/databases/(default)/documents/users/{uid}";
            string commitUrl = $"https://firestore.googleapis.com/v1/projects/{projectId}/databases/(default)/documents:commit";
            string nowIso = DateTime.UtcNow.ToString("O");

            var writes = new List<object>();
            bool hasCat = false;
            bool hasAct = false;
            bool hasCfg = false;
            bool hasLogs = false;
            UserConfig? latestCfgPayload = null;

            foreach (OfflineMutation item in queue)
            {
                switch (item.Type)
                {
                    case MutationType.UpsertCategory when item.CategoryPayload is not null:
                        writes.Add(BuildCategoryWrite(baseDocs, item.CategoryPayload, nowIso));
                        hasCat = true;
                        break;
                    case MutationType.UpsertActivity when item.ActivityPayload is not null:
                        writes.Add(BuildActivityWrite(baseDocs, item.ActivityPayload, nowIso));
                        hasAct = true;
                        break;
                    case MutationType.DeleteCategory when !string.IsNullOrEmpty(item.CategoryId):
                        writes.Add(new { delete = $"{baseDocs}/categories/{Uri.EscapeDataString(item.CategoryId)}" });
                        hasCat = true;
                        break;
                    case MutationType.DeleteActivity when !string.IsNullOrEmpty(item.ActivityId):
                        writes.Add(new { delete = $"{baseDocs}/activities/{Uri.EscapeDataString(item.ActivityId)}" });
                        hasAct = true;
                        break;
                    case MutationType.ReplaceMonthLog when item.MonthLogPayload is not null:
                        writes.Add(BuildMonthLogWrite(baseDocs, item.MonthLogPayload, nowIso));
                        hasLogs = true;
                        break;
                    case MutationType.UpdateConfig when item.ConfigPayload is not null:
                        latestCfgPayload = item.ConfigPayload;
                        hasCfg = true;
                        break;
                }
            }

            if (writes.Count == 0 && !hasCfg)
            {
                await _cacheStore.SaveMutationsAsync([]);
                return;
            }

            var snapshot = await _cacheStore.LoadSnapshotAsync();
            string newCatsRev = hasCat ? GenerateRevisionStamp() : snapshot.Config.CategoriesRev;
            string newActsRev = hasAct ? GenerateRevisionStamp() : snapshot.Config.ActivitiesRev;
            string newCfgRev = hasCfg ? GenerateRevisionStamp() : snapshot.Config.ConfigRev;
            string newLogsRev = hasLogs ? GenerateRevisionStamp() : snapshot.Config.LogsRev;

            var configFields = new Dictionary<string, object>
            {
                ["lastModifiedBy"] = new { stringValue = "PC" },
                ["updatedAt"] = new { stringValue = nowIso }
            };
            var configMask = new List<string> { "lastModifiedBy", "updatedAt" };

            if (hasCat)
            {
                configFields["categoriesRev"] = new { stringValue = newCatsRev };
                configMask.Add("categoriesRev");
            }
            if (hasAct)
            {
                configFields["activitiesRev"] = new { stringValue = newActsRev };
                configMask.Add("activitiesRev");
            }
            if (hasLogs)
            {
                configFields["logsRev"] = new { stringValue = newLogsRev };
                configMask.Add("logsRev");
            }
            if (hasCfg && latestCfgPayload is not null)
            {
                configFields["firstUseDate"] = new { stringValue = latestCfgPayload.FirstUseDate };
                configFields["dayRolloverHour"] = new { integerValue = latestCfgPayload.DayRolloverHour.ToString() };
                configFields["sidebarCategoryIds"] = EncodeNullableStringArrayField(latestCfgPayload.SidebarCategoryIds);
                configFields["configRev"] = new { stringValue = newCfgRev };
                configMask.AddRange(["firstUseDate", "dayRolloverHour", "sidebarCategoryIds", "configRev"]);
            }

            writes.Add(new
            {
                update = new
                {
                    name = $"{baseDocs}/config/main",
                    fields = configFields
                },
                updateMask = new { fieldPaths = configMask.ToArray() }
            });

            var sw = Stopwatch.StartNew();
            await SendPostJsonAsync(commitUrl, token, new { writes });
            sw.Stop();

            await _cacheStore.SaveMutationsAsync([]);
            _lastLocalMutationUtc = DateTime.UtcNow;

            snapshot = await _cacheStore.LoadSnapshotAsync();
            if (hasCat)
            {
                snapshot.Config.CategoriesRev = newCatsRev;
                snapshot.SyncedCategoriesRev = newCatsRev;
            }
            if (hasAct)
            {
                snapshot.Config.ActivitiesRev = newActsRev;
                snapshot.SyncedActivitiesRev = newActsRev;
            }
            if (hasCfg)
            {
                snapshot.Config.ConfigRev = newCfgRev;
                snapshot.SyncedConfigRev = newCfgRev;
            }
            if (hasLogs)
            {
                snapshot.Config.LogsRev = newLogsRev;
                snapshot.SyncedLogsRev = newLogsRev;
            }
            await _cacheStore.SaveSnapshotAsync(snapshot);

            NotifyTelemetry(true, $"PC · {sw.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            LogDiag($"FlushStructuralMutationsAsync error: {ex.Message}");
            NotifyTelemetry(false, "Offline");
        }
        finally
        {
            _syncLock.Release();
            Interlocked.Decrement(ref _inFlightWrites);
        }
    }

    /// <summary>
    /// Delta Watchdog: consulta únicamente 1 documento (config/main) para verificar qué dominios cambiaron
    /// en el servidor (logs, categorías/íconos/orden, actividades o configuración de barra lateral).
    /// </summary>
    private async Task CheckRemoteDeltaAsync()
    {
        if (DateTime.UtcNow < _readBackoffUntilUtc) return;
        if (!_pendingToggles.IsEmpty || Volatile.Read(ref _inFlightWrites) > 0) return;
        if ((DateTime.UtcNow - _lastLocalMutationUtc).TotalMilliseconds < 2500) return;

        long epochAtStart = Interlocked.Read(ref _mutationEpoch);
        var sw = Stopwatch.StartNew();

        await _syncLock.WaitAsync();
        try
        {
            _lastDeltaCheckUtc = DateTime.UtcNow;
            if (Interlocked.Read(ref _mutationEpoch) != epochAtStart || !_pendingToggles.IsEmpty)
            {
                return;
            }

            string? token = await _authService.GetValidIdTokenAsync(_settings, _cacheStore);
            string? uid = _authService.CurrentUid;
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(uid))
            {
                return;
            }

            string projectId = FirebaseAuthRestService.DefaultProjectId;
            string baseUrl = $"https://firestore.googleapis.com/v1/projects/{projectId}/databases/(default)/documents/users/{uid}";

            var (cfgDoc, cfgNotFound) = await GetSingleDocumentAsync($"{baseUrl}/config/main", token);
            if (Interlocked.Read(ref _mutationEpoch) != epochAtStart || !_pendingToggles.IsEmpty)
            {
                cfgDoc?.Dispose();
                return;
            }

            if (cfgNotFound)
            {
                cfgDoc?.Dispose();
                var snap = await _cacheStore.LoadSnapshotAsync();
                string baseDocs = $"projects/{projectId}/databases/(default)/documents/users/{uid}";
                await SeedInitialDataToFirestoreAsync(baseDocs, token, snap);
                return;
            }

            if (cfgDoc is null)
            {
                NotifyTelemetry(false, "Offline");
                return;
            }

            UserConfig remoteCfg = ParseUserConfig(cfgDoc.RootElement, out string lastOrigin);
            cfgDoc.Dispose();

            var snapshot = await _cacheStore.LoadSnapshotAsync();
            List<OfflineMutation> pendingStructural = await _cacheStore.LoadMutationsAsync();

            bool pendingCat = pendingStructural.Any(m => m.Type is MutationType.UpsertCategory or MutationType.DeleteCategory);
            bool pendingAct = pendingStructural.Any(m => m.Type is MutationType.UpsertActivity or MutationType.DeleteActivity);
            bool pendingCfg = pendingStructural.Any(m => m.Type == MutationType.UpdateConfig);

            bool legacyMetaDue = (DateTime.UtcNow - _lastLegacyMetaPullUtc).TotalMinutes >= 10;
            bool needCats = !pendingCat &&
                            ((!string.IsNullOrEmpty(remoteCfg.CategoriesRev) && remoteCfg.CategoriesRev != snapshot.SyncedCategoriesRev) ||
                             (string.IsNullOrEmpty(remoteCfg.CategoriesRev) && legacyMetaDue));

            bool needActs = !pendingAct &&
                            ((!string.IsNullOrEmpty(remoteCfg.ActivitiesRev) && remoteCfg.ActivitiesRev != snapshot.SyncedActivitiesRev) ||
                             (string.IsNullOrEmpty(remoteCfg.ActivitiesRev) && legacyMetaDue));

            bool needLogs = _pendingToggles.IsEmpty &&
                            ((!string.IsNullOrEmpty(remoteCfg.LogsRev) && remoteCfg.LogsRev != snapshot.SyncedLogsRev) ||
                             (string.IsNullOrEmpty(remoteCfg.LogsRev) && (DateTime.UtcNow - _lastLegacyLogPullUtc).TotalSeconds >= 60));

            if (string.IsNullOrEmpty(remoteCfg.CategoriesRev) && string.IsNullOrEmpty(remoteCfg.ActivitiesRev) && legacyMetaDue)
            {
                _lastLegacyMetaPullUtc = DateTime.UtcNow;
            }
            if (string.IsNullOrEmpty(remoteCfg.LogsRev) && needLogs)
            {
                _lastLegacyLogPullUtc = DateTime.UtcNow;
            }

            bool needCfg = !pendingCfg &&
                           ((!string.IsNullOrEmpty(remoteCfg.ConfigRev) && remoteCfg.ConfigRev != snapshot.SyncedConfigRev) ||
                            remoteCfg.FirstUseDate != snapshot.Config.FirstUseDate ||
                            remoteCfg.DayRolloverHour != snapshot.Config.DayRolloverHour ||
                            !AreNullableStringListsEqual(remoteCfg.SidebarCategoryIds, snapshot.Config.SidebarCategoryIds));

            bool changed = false;

            if (needCfg)
            {
                snapshot.Config.FirstUseDate = remoteCfg.FirstUseDate;
                snapshot.Config.DayRolloverHour = remoteCfg.DayRolloverHour;
                snapshot.Config.SidebarCategoryIds = remoteCfg.SidebarCategoryIds is null
                    ? null
                    : [.. remoteCfg.SidebarCategoryIds];
                snapshot.Config.ConfigRev = remoteCfg.ConfigRev;
                snapshot.Config.UpdatedAt = remoteCfg.UpdatedAt;
                snapshot.SyncedConfigRev = remoteCfg.ConfigRev;
                changed = true;
            }

            if (needCats)
            {
                using JsonDocument? catsJson = await GetJsonDocumentAsync($"{baseUrl}/categories?pageSize=100", token);
                if (catsJson is not null &&
                    catsJson.RootElement.TryGetProperty("documents", out JsonElement catDocs) &&
                    Interlocked.Read(ref _mutationEpoch) == epochAtStart)
                {
                    var parsedCats = ParseCategories(catDocs);
                    if (parsedCats.Count > 0)
                    {
                        snapshot.Categories = parsedCats.OrderBy(c => c.Order).ToList();
                        snapshot.Config.CategoriesRev = remoteCfg.CategoriesRev;
                        snapshot.SyncedCategoriesRev = remoteCfg.CategoriesRev;
                        changed = true;
                    }
                }
            }

            if (needActs)
            {
                using JsonDocument? actsJson = await GetJsonDocumentAsync($"{baseUrl}/activities?pageSize=200", token);
                if (actsJson is not null &&
                    actsJson.RootElement.TryGetProperty("documents", out JsonElement actDocs) &&
                    Interlocked.Read(ref _mutationEpoch) == epochAtStart)
                {
                    var parsedActs = ParseActivities(actDocs);
                    if (parsedActs.Count > 0)
                    {
                        snapshot.Activities = parsedActs.OrderBy(a => a.Order).ToList();
                        snapshot.Config.ActivitiesRev = remoteCfg.ActivitiesRev;
                        snapshot.SyncedActivitiesRev = remoteCfg.ActivitiesRev;
                        changed = true;
                    }
                }
            }

            if (needLogs)
            {
                if (await PullActiveMonthsLogsAsync(baseUrl, token, snapshot, epochAtStart))
                {
                    snapshot.Config.LogsRev = remoteCfg.LogsRev;
                    snapshot.SyncedLogsRev = remoteCfg.LogsRev;
                    changed = true;
                }
            }

            if (Interlocked.Read(ref _mutationEpoch) != epochAtStart)
            {
                return;
            }

            if (changed)
            {
                ReapplyPendingToggles(snapshot);
                await _cacheStore.SaveSnapshotAsync(snapshot);
                RemoteSnapshotUpdated?.Invoke(snapshot, epochAtStart);
            }

            sw.Stop();
            NotifyTelemetry(true, $"{(string.IsNullOrEmpty(lastOrigin) ? "PC" : lastOrigin)} · {sw.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            LogDiag($"CheckRemoteDeltaAsync error: {ex.Message}");
            NotifyTelemetry(false, "Offline");
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task<bool> PullActiveMonthsLogsAsync(string baseUrl, string token, LocalCacheSnapshot snapshot, long epochAtStart)
    {
        DateOnly logicalToday = LogicalDateService.GetLogicalToday(snapshot.Config.DayRolloverHour);
        var targetMonths = new List<DateOnly> { logicalToday };
        if (logicalToday.Day <= 2)
        {
            targetMonths.Add(logicalToday.AddMonths(-1));
        }

        bool anyFetched = false;
        foreach (DateOnly refDate in targetMonths)
        {
            string ym = LogicalDateService.ToYearMonthKey(refDate);
            string docId = LogicalDateService.ToDocumentId(refDate);
            var (docJson, notFound) = await GetSingleDocumentAsync($"{baseUrl}/activity_logs/{docId}", token);

            if (Interlocked.Read(ref _mutationEpoch) != epochAtStart || !_pendingToggles.IsEmpty)
            {
                docJson?.Dispose();
                return false;
            }

            if (docJson is not null)
            {
                snapshot.MonthlyLogs[ym] = ParseSingleMonthLog(docJson.RootElement, ym, out _);
                docJson.Dispose();
                anyFetched = true;
            }
            else if (notFound)
            {
                snapshot.MonthlyLogs.Remove(ym);
                anyFetched = true;
            }
        }

        return anyFetched;
    }

    private async Task PullRemoteChangesAsync(bool seedIfEmpty, bool ignoreCooldown)
    {
        if (!ignoreCooldown)
        {
            if (DateTime.UtcNow < _readBackoffUntilUtc) return;
            if (!_pendingToggles.IsEmpty || Volatile.Read(ref _inFlightWrites) > 0) return;
            if ((DateTime.UtcNow - _lastLocalMutationUtc).TotalMilliseconds < 2500) return;
        }

        long epochAtStart = Interlocked.Read(ref _mutationEpoch);
        var sw = Stopwatch.StartNew();

        await _syncLock.WaitAsync();
        try
        {
            if (Interlocked.Read(ref _mutationEpoch) != epochAtStart || !_pendingToggles.IsEmpty)
            {
                return;
            }

            string? token = await _authService.GetValidIdTokenAsync(_settings, _cacheStore);
            string? uid = _authService.CurrentUid;
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(uid))
            {
                return;
            }

            string projectId = FirebaseAuthRestService.DefaultProjectId;
            string baseUrl = $"https://firestore.googleapis.com/v1/projects/{projectId}/databases/(default)/documents/users/{uid}";
            string baseDocs = $"projects/{projectId}/databases/(default)/documents/users/{uid}";

            var snapshot = await _cacheStore.LoadSnapshotAsync();
            List<OfflineMutation> pendingStructural = await _cacheStore.LoadMutationsAsync();
            bool pendingCat = pendingStructural.Any(m => m.Type is MutationType.UpsertCategory or MutationType.DeleteCategory);
            bool pendingAct = pendingStructural.Any(m => m.Type is MutationType.UpsertActivity or MutationType.DeleteActivity);
            bool pendingCfg = pendingStructural.Any(m => m.Type == MutationType.UpdateConfig);

            string lastOrigin = "PC";
            var (cfgDoc, cfgNotFound) = await GetSingleDocumentAsync($"{baseUrl}/config/main", token);
            if (cfgDoc is not null)
            {
                UserConfig remoteCfg = ParseUserConfig(cfgDoc.RootElement, out lastOrigin);
                cfgDoc.Dispose();
                if (!pendingCfg && Interlocked.Read(ref _mutationEpoch) == epochAtStart)
                {
                    snapshot.Config.FirstUseDate = remoteCfg.FirstUseDate;
                    snapshot.Config.DayRolloverHour = remoteCfg.DayRolloverHour;
                    snapshot.Config.SidebarCategoryIds = remoteCfg.SidebarCategoryIds is null
                        ? null
                        : [.. remoteCfg.SidebarCategoryIds];
                    snapshot.Config.ConfigRev = remoteCfg.ConfigRev;
                    snapshot.SyncedConfigRev = remoteCfg.ConfigRev;
                }
                snapshot.Config.LogsRev = remoteCfg.LogsRev;
                snapshot.Config.CategoriesRev = remoteCfg.CategoriesRev;
                snapshot.Config.ActivitiesRev = remoteCfg.ActivitiesRev;
                if (!pendingCat) snapshot.SyncedCategoriesRev = remoteCfg.CategoriesRev;
                if (!pendingAct) snapshot.SyncedActivitiesRev = remoteCfg.ActivitiesRev;
                if (_pendingToggles.IsEmpty) snapshot.SyncedLogsRev = remoteCfg.LogsRev;
            }

            using JsonDocument? catsJson = await GetJsonDocumentAsync($"{baseUrl}/categories?pageSize=100", token);
            if (catsJson is not null && catsJson.RootElement.TryGetProperty("documents", out JsonElement catDocs))
            {
                var parsedCats = ParseCategories(catDocs);
                if (parsedCats.Count > 0 && Interlocked.Read(ref _mutationEpoch) == epochAtStart && !pendingCat)
                {
                    snapshot.Categories = parsedCats.OrderBy(c => c.Order).ToList();
                }
            }
            else if ((seedIfEmpty || cfgNotFound) && catsJson is not null)
            {
                await SeedInitialDataToFirestoreAsync(baseDocs, token, snapshot);
            }

            using JsonDocument? actsJson = await GetJsonDocumentAsync($"{baseUrl}/activities?pageSize=200", token);
            if (actsJson is not null && actsJson.RootElement.TryGetProperty("documents", out JsonElement actDocs))
            {
                var parsedActs = ParseActivities(actDocs);
                if (parsedActs.Count > 0 && Interlocked.Read(ref _mutationEpoch) == epochAtStart && !pendingAct)
                {
                    snapshot.Activities = parsedActs.OrderBy(a => a.Order).ToList();
                }
            }

            using JsonDocument? logsJson = await GetJsonDocumentAsync($"{baseUrl}/activity_logs?pageSize=24", token);
            if (Interlocked.Read(ref _mutationEpoch) != epochAtStart || !_pendingToggles.IsEmpty)
            {
                return;
            }

            if (logsJson is null)
            {
                NotifyTelemetry(false, "Offline");
                return;
            }

            if (logsJson.RootElement.TryGetProperty("documents", out JsonElement logDocs))
            {
                var (parsedLogs, latestModifiedBy) = ParseMonthlyLogs(logDocs);
                snapshot.MonthlyLogs = parsedLogs;
                if (!string.IsNullOrEmpty(latestModifiedBy))
                {
                    lastOrigin = latestModifiedBy;
                }
            }
            else
            {
                snapshot.MonthlyLogs.Clear();
            }

            ReapplyPendingToggles(snapshot);

            await _cacheStore.SaveSnapshotAsync(snapshot);
            _lastLegacyMetaPullUtc = DateTime.UtcNow;
            _lastLegacyLogPullUtc = DateTime.UtcNow;
            _lastDeltaCheckUtc = DateTime.UtcNow;
            RemoteSnapshotUpdated?.Invoke(snapshot, epochAtStart);

            sw.Stop();
            NotifyTelemetry(true, $"{(string.IsNullOrEmpty(lastOrigin) ? "PC" : lastOrigin)} · {sw.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            LogDiag($"PullRemoteChangesAsync error: {ex.Message}");
            NotifyTelemetry(false, "Offline");
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private void ReapplyPendingToggles(LocalCacheSnapshot snapshot)
    {
        foreach (var pending in _pendingToggles.Values)
        {
            if (!snapshot.MonthlyLogs.TryGetValue(pending.YearMonth, out var mLog))
            {
                mLog = new MonthlyActivityLog { YearMonth = pending.YearMonth };
                snapshot.MonthlyLogs[pending.YearMonth] = mLog;
            }
            if (!mLog.Days.TryGetValue(pending.DayKey, out var dList))
            {
                dList = [];
                mLog.Days[pending.DayKey] = dList;
            }
            if (pending.IsCompleted && !dList.Contains(pending.ActivityId))
            {
                dList.Add(pending.ActivityId);
            }
            else if (!pending.IsCompleted)
            {
                dList.Remove(pending.ActivityId);
            }
        }
    }

    private async Task SeedInitialDataToFirestoreAsync(string baseDocs, string token, LocalCacheSnapshot snapshot)
    {
        string projectId = FirebaseAuthRestService.DefaultProjectId;
        string commitUrl = $"https://firestore.googleapis.com/v1/projects/{projectId}/databases/(default)/documents:commit";
        string nowIso = DateTime.UtcNow.ToString("O");

        var writes = new List<object>
        {
            BuildFullConfigWrite(baseDocs, snapshot.Config, nowIso)
        };
        foreach (CategoryItem cat in snapshot.Categories)
        {
            writes.Add(BuildCategoryWrite(baseDocs, cat, nowIso));
        }
        foreach (ActivityItem act in snapshot.Activities)
        {
            writes.Add(BuildActivityWrite(baseDocs, act, nowIso));
        }

        await SendPostJsonAsync(commitUrl, token, new { writes });
    }

    private static object BuildFullConfigWrite(string baseDocs, UserConfig cfg, string nowIso)
    {
        return new
        {
            update = new
            {
                name = $"{baseDocs}/config/main",
                fields = new Dictionary<string, object>
                {
                    ["firstUseDate"] = new { stringValue = cfg.FirstUseDate },
                    ["dayRolloverHour"] = new { integerValue = cfg.DayRolloverHour.ToString() },
                    ["sidebarCategoryIds"] = EncodeNullableStringArrayField(cfg.SidebarCategoryIds),
                    ["logsRev"] = new { stringValue = cfg.LogsRev ?? string.Empty },
                    ["categoriesRev"] = new { stringValue = cfg.CategoriesRev ?? string.Empty },
                    ["activitiesRev"] = new { stringValue = cfg.ActivitiesRev ?? string.Empty },
                    ["configRev"] = new { stringValue = cfg.ConfigRev ?? string.Empty },
                    ["lastModifiedBy"] = new { stringValue = "PC" },
                    ["updatedAt"] = new { stringValue = nowIso }
                }
            }
        };
    }

    private static object BuildMonthLogWrite(string baseDocs, MonthlyActivityLog log, string nowIso)
    {
        string logDocId = $"logs_{log.YearMonth.Replace('-', '_')}";
        var dayFields = new Dictionary<string, object>();
        foreach (var (dayKey, ids) in log.Days)
        {
            var values = ids.Select(id => (object)new { stringValue = id }).ToArray();
            dayFields[dayKey] = new { arrayValue = new { values } };
        }

        return new
        {
            update = new
            {
                name = $"{baseDocs}/activity_logs/{logDocId}",
                fields = new Dictionary<string, object>
                {
                    ["yearMonth"] = new { stringValue = log.YearMonth },
                    ["days"] = new { mapValue = new { fields = dayFields } },
                    ["lastModifiedBy"] = new { stringValue = "PC" },
                    ["updatedAt"] = new { stringValue = nowIso }
                }
            }
        };
    }

    private static object BuildCategoryWrite(string baseDocs, CategoryItem cat, string nowIso)
    {
        return new
        {
            update = new
            {
                name = $"{baseDocs}/categories/{Uri.EscapeDataString(cat.Id)}",
                fields = new Dictionary<string, object>
                {
                    ["id"] = new { stringValue = cat.Id },
                    ["name"] = new { stringValue = cat.Name },
                    ["icon"] = new { stringValue = cat.Icon ?? string.Empty },
                    ["order"] = new { integerValue = cat.Order.ToString() },
                    ["isArchived"] = new { booleanValue = cat.IsArchived },
                    ["createdAt"] = new { stringValue = cat.CreatedAt },
                    ["lastModifiedBy"] = new { stringValue = "PC" },
                    ["updatedAt"] = new { stringValue = nowIso }
                }
            }
        };
    }

    private static object BuildActivityWrite(string baseDocs, ActivityItem act, string nowIso)
    {
        var attachmentValues = act.Attachments.Select(a => new
        {
            mapValue = new
            {
                fields = new Dictionary<string, object>
                {
                    ["name"] = new { stringValue = a.Name },
                    ["url"] = new { stringValue = a.Url },
                    ["type"] = new { stringValue = a.Type }
                }
            }
        }).ToArray();

        var fields = new Dictionary<string, object>
        {
            ["id"] = new { stringValue = act.Id },
            ["categoryId"] = new { stringValue = act.CategoryId },
            ["name"] = new { stringValue = act.Name },
            ["order"] = new { integerValue = act.Order.ToString() },
            ["hasDetail"] = new { booleanValue = act.HasDetail },
            ["markdownContent"] = new { stringValue = act.MarkdownContent ?? string.Empty },
            ["attachments"] = new { arrayValue = new { values = attachmentValues } },
            ["isArchived"] = new { booleanValue = act.IsArchived },
            ["createdAt"] = new { stringValue = act.CreatedAt },
            ["lastModifiedBy"] = new { stringValue = "PC" },
            ["updatedAt"] = new { stringValue = nowIso }
        };

        if (!string.IsNullOrEmpty(act.ArchivedAt))
        {
            fields["archivedAt"] = new { stringValue = act.ArchivedAt };
        }

        return new
        {
            update = new
            {
                name = $"{baseDocs}/activities/{Uri.EscapeDataString(act.Id)}",
                fields
            }
        };
    }

    private static object EncodeNullableStringArrayField(List<string>? ids)
    {
        if (ids is null)
        {
            return new Dictionary<string, object?> { ["nullValue"] = null };
        }
        return new
        {
            arrayValue = new
            {
                values = ids.Select(id => new { stringValue = id }).ToArray()
            }
        };
    }

    private static UserConfig ParseUserConfig(JsonElement doc, out string modifiedBy)
    {
        modifiedBy = "PC";
        if (!doc.TryGetProperty("fields", out JsonElement f))
        {
            return new UserConfig();
        }

        modifiedBy = GetString(f, "lastModifiedBy", "PC");
        List<string>? sidebarIds = null;
        if (f.TryGetProperty("sidebarCategoryIds", out JsonElement sideProp))
        {
            if (sideProp.TryGetProperty("arrayValue", out JsonElement arrVal))
            {
                sidebarIds = [];
                if (arrVal.TryGetProperty("values", out JsonElement vals))
                {
                    foreach (JsonElement item in vals.EnumerateArray())
                    {
                        if (item.TryGetProperty("stringValue", out JsonElement sv) &&
                            !string.IsNullOrWhiteSpace(sv.GetString()))
                        {
                            sidebarIds.Add(sv.GetString()!);
                        }
                    }
                }
            }
        }

        return new UserConfig
        {
            FirstUseDate = GetString(f, "firstUseDate", LogicalDateService.GetLogicalToday().ToString("yyyy-MM-dd")),
            DayRolloverHour = GetInt(f, "dayRolloverHour", 4),
            SidebarCategoryIds = sidebarIds,
            LogsRev = GetString(f, "logsRev", string.Empty),
            CategoriesRev = GetString(f, "categoriesRev", string.Empty),
            ActivitiesRev = GetString(f, "activitiesRev", string.Empty),
            ConfigRev = GetString(f, "configRev", string.Empty),
            UpdatedAt = GetString(f, "updatedAt", DateTime.UtcNow.ToString("O"))
        };
    }

    private static List<CategoryItem> ParseCategories(JsonElement docsArray)
    {
        var list = new List<CategoryItem>();
        foreach (JsonElement doc in docsArray.EnumerateArray())
        {
            if (!doc.TryGetProperty("fields", out JsonElement f)) continue;
            string docId = ExtractDocId(doc);
            list.Add(new CategoryItem
            {
                Id = GetString(f, "id", docId),
                Name = GetString(f, "name", ""),
                Icon = GetString(f, "icon", ""),
                Order = GetInt(f, "order", 1),
                IsArchived = GetBool(f, "isArchived", false),
                CreatedAt = GetString(f, "createdAt", "")
            });
        }
        return list;
    }

    private static List<ActivityItem> ParseActivities(JsonElement docsArray)
    {
        var list = new List<ActivityItem>();
        foreach (JsonElement doc in docsArray.EnumerateArray())
        {
            if (!doc.TryGetProperty("fields", out JsonElement f)) continue;
            string docId = ExtractDocId(doc);
            var attachments = new List<AttachmentItem>();

            if (f.TryGetProperty("attachments", out JsonElement attProp) &&
                attProp.TryGetProperty("arrayValue", out JsonElement arrVal) &&
                arrVal.TryGetProperty("values", out JsonElement vals))
            {
                foreach (JsonElement v in vals.EnumerateArray())
                {
                    if (v.TryGetProperty("mapValue", out JsonElement mv) &&
                        mv.TryGetProperty("fields", out JsonElement af))
                    {
                        attachments.Add(new AttachmentItem
                        {
                            Name = GetString(af, "name", ""),
                            Url = GetString(af, "url", ""),
                            Type = GetString(af, "type", "pdf")
                        });
                    }
                }
            }

            list.Add(new ActivityItem
            {
                Id = GetString(f, "id", docId),
                CategoryId = GetString(f, "categoryId", ""),
                Name = GetString(f, "name", ""),
                Order = GetInt(f, "order", 1),
                HasDetail = GetBool(f, "hasDetail", false),
                MarkdownContent = GetString(f, "markdownContent", ""),
                Attachments = attachments,
                IsArchived = GetBool(f, "isArchived", false),
                CreatedAt = GetString(f, "createdAt", ""),
                ArchivedAt = f.TryGetProperty("archivedAt", out _) ? GetString(f, "archivedAt", "") : null
            });
        }
        return list;
    }

    private static MonthlyActivityLog ParseSingleMonthLog(JsonElement doc, string fallbackYm, out string modifiedBy)
    {
        modifiedBy = "PC";
        if (!doc.TryGetProperty("fields", out JsonElement f))
        {
            return new MonthlyActivityLog { YearMonth = fallbackYm };
        }

        string docId = ExtractDocId(doc);
        string ym = GetString(f, "yearMonth", string.IsNullOrEmpty(docId) ? fallbackYm : docId.Replace("logs_", "").Replace('_', '-'));
        string updatedAt = GetString(f, "updatedAt", "");
        modifiedBy = GetString(f, "lastModifiedBy", "PC");

        var daysMap = new Dictionary<string, List<string>>();
        if (f.TryGetProperty("days", out JsonElement daysProp) &&
            daysProp.TryGetProperty("mapValue", out JsonElement mapVal) &&
            mapVal.TryGetProperty("fields", out JsonElement dayFields))
        {
            foreach (JsonProperty dayProp in dayFields.EnumerateObject())
            {
                var actIds = new List<string>();
                if (dayProp.Value.TryGetProperty("arrayValue", out JsonElement arr) &&
                    arr.TryGetProperty("values", out JsonElement vals))
                {
                    foreach (JsonElement item in vals.EnumerateArray())
                    {
                        if (item.TryGetProperty("stringValue", out JsonElement sv) &&
                            !string.IsNullOrWhiteSpace(sv.GetString()))
                        {
                            actIds.Add(sv.GetString()!);
                        }
                    }
                }
                daysMap[dayProp.Name] = actIds.Distinct().ToList();
            }
        }

        return new MonthlyActivityLog
        {
            YearMonth = ym,
            Days = daysMap,
            UpdatedAt = updatedAt
        };
    }

    private static (Dictionary<string, MonthlyActivityLog> Logs, string LatestModifiedBy) ParseMonthlyLogs(JsonElement docsArray)
    {
        var result = new Dictionary<string, MonthlyActivityLog>();
        string latestOrigin = "PC";
        string latestTimestamp = "";

        foreach (JsonElement doc in docsArray.EnumerateArray())
        {
            MonthlyActivityLog log = ParseSingleMonthLog(doc, "", out string modifiedBy);
            if (string.IsNullOrEmpty(log.YearMonth)) continue;

            if (string.CompareOrdinal(log.UpdatedAt, latestTimestamp) >= 0 && !string.IsNullOrEmpty(modifiedBy))
            {
                latestTimestamp = log.UpdatedAt;
                latestOrigin = modifiedBy;
            }

            result[log.YearMonth] = log;
        }

        return (result, latestOrigin);
    }

    private static bool AreNullableStringListsEqual(List<string>? a, List<string>? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        return a.Count == b.Count && a.SequenceEqual(b, StringComparer.Ordinal);
    }

    private static string GenerateRevisionStamp()
        => $"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{Guid.NewGuid():N}"[..20];

    private static string ExtractDocId(JsonElement doc)
    {
        if (doc.TryGetProperty("name", out JsonElement nameProp))
        {
            string full = nameProp.GetString() ?? "";
            int idx = full.LastIndexOf('/');
            return idx >= 0 ? full[(idx + 1)..] : full;
        }
        return string.Empty;
    }

    private static string GetString(JsonElement fields, string key, string fallback)
    {
        if (fields.TryGetProperty(key, out JsonElement prop) &&
            prop.TryGetProperty("stringValue", out JsonElement val))
        {
            return val.GetString() ?? fallback;
        }
        return fallback;
    }

    private static int GetInt(JsonElement fields, string key, int fallback)
    {
        if (fields.TryGetProperty(key, out JsonElement prop) &&
            prop.TryGetProperty("integerValue", out JsonElement val) &&
            int.TryParse(val.GetString(), out int parsed))
        {
            return parsed;
        }
        return fallback;
    }

    private static bool GetBool(JsonElement fields, string key, bool fallback)
    {
        if (fields.TryGetProperty(key, out JsonElement prop) &&
            prop.TryGetProperty("booleanValue", out JsonElement val))
        {
            return val.GetBoolean();
        }
        return fallback;
    }

    private async Task<(JsonDocument? Doc, bool NotFound)> GetSingleDocumentAsync(string url, string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await _httpClient.SendAsync(req);
        if (resp.StatusCode == HttpStatusCode.NotFound)
        {
            return (null, true);
        }
        string body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            HandleReadFailure((int)resp.StatusCode, resp.ReasonPhrase, body, "GET_DOC");
            return (null, false);
        }
        return (JsonDocument.Parse(body), false);
    }

    private async Task<JsonDocument?> GetJsonDocumentAsync(string url, string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await _httpClient.SendAsync(req);
        string body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            HandleReadFailure((int)resp.StatusCode, resp.ReasonPhrase, body, "GET");
            return null;
        }
        return JsonDocument.Parse(body);
    }

    private async Task SendPostJsonAsync(string url, string token, object payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await _httpClient.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            string errBody = await resp.Content.ReadAsStringAsync();
            HandleWriteFailure((int)resp.StatusCode, resp.ReasonPhrase, errBody, "POST");
            resp.EnsureSuccessStatusCode();
        }
    }

    private void HandleReadFailure(int statusCode, string? reason, string body, string verb)
    {
        if (statusCode == 429)
        {
            _readBackoffUntilUtc = DateTime.UtcNow.AddMinutes(5);
        }
        LogDiag($"{verb} {statusCode} {reason}: {TruncateBody(body)}");
    }

    private void HandleWriteFailure(int statusCode, string? reason, string body, string verb)
    {
        if (statusCode == 429)
        {
            _writeBackoffUntilUtc = DateTime.UtcNow.AddMinutes(5);
        }
        LogDiag($"{verb} {statusCode} {reason}: {TruncateBody(body)}");
    }

    private static string TruncateBody(string body)
        => string.IsNullOrEmpty(body) ? "" : (body.Length > 400 ? body[..400] : body);

    private void LogDiag(string message)
    {
        try
        {
            File.AppendAllText(_diagLogPath, $"[{DateTime.Now:O}] {message}\n");
        }
        catch
        {
        }
    }

    private void StartWatchdogPollingLoop()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        _pollTimer = new PeriodicTimer(TimeSpan.FromSeconds(8));

        _ = Task.Run(async () =>
        {
            int tick = 0;
            try
            {
                while (await _pollTimer.WaitForNextTickAsync(_cts.Token))
                {
                    tick++;

                    if (DateTime.UtcNow >= _writeBackoffUntilUtc)
                    {
                        if (!_pendingToggles.IsEmpty && (DateTime.UtcNow - _lastLocalMutationUtc).TotalMilliseconds >= 350)
                        {
                            await FlushCoalescedTogglesAsync();
                        }
                        await FlushStructuralMutationsAsync();
                    }

                    if (DateTime.UtcNow < _readBackoffUntilUtc) continue;

                    // Ventana activa: consulta config/main cada 8 s (1 lectura). Inactiva/minimizada: cada ~64 s.
                    if (!_isWindowActive && tick % 8 != 0)
                    {
                        continue;
                    }

                    if (tick % 75 == 0)
                    {
                        await PullRemoteChangesAsync(seedIfEmpty: false, ignoreCooldown: false);
                    }
                    else
                    {
                        await CheckRemoteDeltaAsync();
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    private void OnNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (e.IsAvailable)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(1000);
                _readBackoffUntilUtc = DateTime.MinValue;
                _writeBackoffUntilUtc = DateTime.MinValue;
                await FlushCoalescedTogglesAsync();
                await FlushStructuralMutationsAsync();
                await CheckRemoteDeltaAsync();
            });
        }
    }

    private void NotifyTelemetry(bool isOnline, string status)
        => SyncTelemetryChanged?.Invoke(isOnline, status);

    public void Dispose()
    {
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
        _debounceCts?.Cancel();
        _cts?.Cancel();
        _pollTimer?.Dispose();
    }
}
