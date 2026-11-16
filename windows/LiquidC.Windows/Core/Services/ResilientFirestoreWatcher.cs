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
/// Motor de sincronización Cloud Firestore optimizado para cuota Spark (50k lecturas/día):
/// - Coalescencia + persistencia en disco de toggles pendientes (cero pérdida ante offline o 429).
/// - Polling ligero cada 60 s leyendo únicamente 1 documento (el mes actual) y pull completo cada 10 min / focus.
/// - Backoff automático de 5 minutos ante HTTP 429 RESOURCE_EXHAUSTED sin borrar nunca el caché local.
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
    private DateTime _lastLocalMutationUtc = DateTime.MinValue;
    private DateTime _lastFullPullUtc = DateTime.MinValue;
    private DateTime _quotaBackoffUntilUtc = DateTime.MinValue;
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

    public async Task StartAuthenticatedSyncAsync(LocalDeviceSettings settings)
    {
        _settings = settings;
        if (!_authService.IsAuthenticated || string.IsNullOrEmpty(_authService.CurrentUid))
        {
            NotifyTelemetry(false, "Offline");
            return;
        }

        // Restaurar cualquier toggle pendiente en disco antes de sincronizar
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
        StartRealtimePollingLoop();
    }

    public void StopSync()
    {
        _debounceCts?.Cancel();
        _cts?.Cancel();
        _pollTimer?.Dispose();
        _pollTimer = null;
        _pendingToggles.Clear();
        _quotaBackoffUntilUtc = DateTime.MinValue;
        NotifyTelemetry(false, "Offline");
    }

    /// <summary>
    /// Registra un toggle de casilla con coalescencia en memoria + respaldo inmediato en disco.
    /// </summary>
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
        if (!_authService.IsAuthenticated || DateTime.UtcNow < _quotaBackoffUntilUtc)
        {
            return;
        }
        if ((DateTime.UtcNow - _lastFullPullUtc).TotalSeconds < 20)
        {
            return;
        }

        await FlushCoalescedTogglesAsync();
        await FlushStructuralMutationsAsync();
        await PullRemoteChangesAsync(seedIfEmpty: false, ignoreCooldown: false);
    }

    public async Task ForceSyncNowAsync()
    {
        if (!_authService.IsAuthenticated) return;
        _quotaBackoffUntilUtc = DateTime.MinValue; // Permite reintento manual explícito
        await FlushCoalescedTogglesAsync();
        await FlushStructuralMutationsAsync();
        await PullRemoteChangesAsync(seedIfEmpty: true, ignoreCooldown: true);
    }

    private async Task FlushCoalescedTogglesAsync()
    {
        if (_pendingToggles.IsEmpty || DateTime.UtcNow < _quotaBackoffUntilUtc) return;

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

            foreach (var monthGroup in batchEntries.GroupBy(kvp => kvp.Value.YearMonth))
            {
                string ym = monthGroup.Key;
                string logDocId = $"logs_{ym.Replace('-', '_')}";
                string logDocName = $"{baseDocs}/activity_logs/{logDocId}";

                var transforms = new List<object>();

                foreach (var dayGroup in monthGroup.GroupBy(x => x.Value.DayKey))
                {
                    string dayKey = dayGroup.Key;
                    string[] toAdd = dayGroup.Where(x => x.Value.IsCompleted).Select(x => x.Value.ActivityId).Distinct().ToArray();
                    string[] toRemove = dayGroup.Where(x => !x.Value.IsCompleted).Select(x => x.Value.ActivityId).Distinct().ToArray();

                    if (toAdd.Length > 0)
                    {
                        transforms.Add(new Dictionary<string, object>
                        {
                            ["fieldPath"] = $"days.`{dayKey}`",
                            ["appendMissingElements"] = new
                            {
                                values = toAdd.Select(id => new { stringValue = id }).ToArray()
                            }
                        });
                    }

                    if (toRemove.Length > 0)
                    {
                        transforms.Add(new Dictionary<string, object>
                        {
                            ["fieldPath"] = $"days.`{dayKey}`",
                            ["removeAllFromArray"] = new
                            {
                                values = toRemove.Select(id => new { stringValue = id }).ToArray()
                            }
                        });
                    }
                }

                if (transforms.Count > 0)
                {
                    var commitPayload = new
                    {
                        writes = new object[]
                        {
                            new
                            {
                                update = new
                                {
                                    name = logDocName,
                                    fields = new Dictionary<string, object>
                                    {
                                        ["yearMonth"] = new { stringValue = ym },
                                        ["lastModifiedBy"] = new { stringValue = "PC" },
                                        ["updatedAt"] = new { stringValue = DateTime.UtcNow.ToString("O") }
                                    }
                                },
                                updateMask = new
                                {
                                    fieldPaths = new[] { "yearMonth", "lastModifiedBy", "updatedAt" }
                                }
                            },
                            new
                            {
                                transform = new
                                {
                                    document = logDocName,
                                    fieldTransforms = transforms
                                }
                            }
                        }
                    };

                    var sw = Stopwatch.StartNew();
                    await SendPostJsonAsync(commitUrl, token, commitPayload);
                    sw.Stop();
                    _lastLocalMutationUtc = DateTime.UtcNow;
                    NotifyTelemetry(true, $"PC · {sw.ElapsedMilliseconds}ms");
                }

                foreach (var kvp in monthGroup)
                {
                    if (_pendingToggles.TryGetValue(kvp.Key, out var current) && current.Epoch == kvp.Value.Epoch)
                    {
                        _pendingToggles.TryRemove(kvp.Key, out _);
                    }
                }
            }

            await _cacheStore.SavePendingTogglesAsync(_pendingToggles.Values);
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
        if (DateTime.UtcNow < _quotaBackoffUntilUtc) return;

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
            var remaining = new List<OfflineMutation>();

            foreach (OfflineMutation item in queue)
            {
                try
                {
                    switch (item.Type)
                    {
                        case MutationType.UpsertActivity when item.ActivityPayload is not null:
                            await UpsertActivityDocumentAsync(baseDocs, token, item.ActivityPayload);
                            break;
                        case MutationType.UpsertCategory when item.CategoryPayload is not null:
                            await UpsertCategoryDocumentAsync(baseDocs, token, item.CategoryPayload);
                            break;
                        case MutationType.UpdateConfig when item.ConfigPayload is not null:
                            await UpsertConfigDocumentAsync(baseDocs, token, item.ConfigPayload);
                            break;
                    }
                }
                catch
                {
                    remaining.Add(item);
                }
            }

            await _cacheStore.SaveMutationsAsync(remaining);
            _lastLocalMutationUtc = DateTime.UtcNow;
        }
        finally
        {
            _syncLock.Release();
            Interlocked.Decrement(ref _inFlightWrites);
        }
    }

    /// <summary>
    /// Polling ligero (1 sola lectura de documento: el mes actual) para cuidar la cuota Spark gratuita.
    /// </summary>
    private async Task PullCurrentMonthLogsOnlyAsync()
    {
        if (DateTime.UtcNow < _quotaBackoffUntilUtc) return;
        if (!_pendingToggles.IsEmpty || Volatile.Read(ref _inFlightWrites) > 0) return;
        if ((DateTime.UtcNow - _lastLocalMutationUtc).TotalMilliseconds < 3000) return;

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

            var snapshot = await _cacheStore.LoadSnapshotAsync();
            DateOnly logicalToday = LogicalDateService.GetLogicalToday(snapshot.Config.DayRolloverHour);
            string ym = LogicalDateService.ToYearMonthKey(logicalToday);
            string docId = LogicalDateService.ToDocumentId(logicalToday);
            string projectId = FirebaseAuthRestService.DefaultProjectId;
            string url = $"https://firestore.googleapis.com/v1/projects/{projectId}/databases/(default)/documents/users/{uid}/activity_logs/{docId}";

            var (docJson, notFound) = await GetSingleDocumentAsync(url, token);

            if (Interlocked.Read(ref _mutationEpoch) != epochAtStart || !_pendingToggles.IsEmpty)
            {
                return;
            }

            if (docJson is null && !notFound)
            {
                NotifyTelemetry(false, "Offline");
                return;
            }

            string lastOrigin = "PC";
            if (docJson is not null)
            {
                MonthlyActivityLog parsed = ParseSingleMonthLog(docJson.RootElement, ym, out lastOrigin);
                snapshot.MonthlyLogs[ym] = parsed;
                docJson.Dispose();
            }
            else if (notFound)
            {
                snapshot.MonthlyLogs.Remove(ym);
            }

            ReapplyPendingToggles(snapshot);
            await _cacheStore.SaveSnapshotAsync(snapshot);
            RemoteSnapshotUpdated?.Invoke(snapshot, epochAtStart);

            sw.Stop();
            NotifyTelemetry(true, $"{lastOrigin} · {sw.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            LogDiag($"PullCurrentMonthLogsOnlyAsync error: {ex.Message}");
            NotifyTelemetry(false, "Offline");
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task PullRemoteChangesAsync(bool seedIfEmpty, bool ignoreCooldown)
    {
        if (!ignoreCooldown)
        {
            if (DateTime.UtcNow < _quotaBackoffUntilUtc) return;
            if (!_pendingToggles.IsEmpty || Volatile.Read(ref _inFlightWrites) > 0) return;
            if ((DateTime.UtcNow - _lastLocalMutationUtc).TotalMilliseconds < 3000) return;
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

            using JsonDocument? catsJson = await GetJsonDocumentAsync($"{baseUrl}/categories?pageSize=100", token);
            if (catsJson is not null && catsJson.RootElement.TryGetProperty("documents", out JsonElement catDocs))
            {
                var parsedCats = ParseCategories(catDocs);
                if (parsedCats.Count > 0 && Interlocked.Read(ref _mutationEpoch) == epochAtStart && !pendingStructural.Any(m => m.Type == MutationType.UpsertCategory))
                {
                    snapshot.Categories = parsedCats.OrderBy(c => c.Order).ToList();
                }
            }
            else if (seedIfEmpty && catsJson is not null)
            {
                await SeedInitialDataToFirestoreAsync(baseDocs, token, snapshot);
            }

            using JsonDocument? actsJson = await GetJsonDocumentAsync($"{baseUrl}/activities?pageSize=200", token);
            if (actsJson is not null && actsJson.RootElement.TryGetProperty("documents", out JsonElement actDocs))
            {
                var parsedActs = ParseActivities(actDocs);
                if (parsedActs.Count > 0 && Interlocked.Read(ref _mutationEpoch) == epochAtStart && !pendingStructural.Any(m => m.Type == MutationType.UpsertActivity))
                {
                    snapshot.Activities = parsedActs.OrderBy(a => a.Order).ToList();
                }
            }

            string lastOrigin = "PC";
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
            _lastFullPullUtc = DateTime.UtcNow;
            RemoteSnapshotUpdated?.Invoke(snapshot, epochAtStart);

            sw.Stop();
            NotifyTelemetry(true, $"{lastOrigin} · {sw.ElapsedMilliseconds}ms");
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
        await UpsertConfigDocumentAsync(baseDocs, token, snapshot.Config);
        foreach (CategoryItem cat in snapshot.Categories)
        {
            await UpsertCategoryDocumentAsync(baseDocs, token, cat);
        }
        foreach (ActivityItem act in snapshot.Activities)
        {
            await UpsertActivityDocumentAsync(baseDocs, token, act);
        }
    }

    private async Task UpsertConfigDocumentAsync(string baseDocs, string token, UserConfig cfg)
    {
        string url = $"https://firestore.googleapis.com/v1/{baseDocs}/config/main";
        var payload = new
        {
            fields = new Dictionary<string, object>
            {
                ["firstUseDate"] = new { stringValue = cfg.FirstUseDate },
                ["dayRolloverHour"] = new { integerValue = cfg.DayRolloverHour.ToString() },
                ["lastModifiedBy"] = new { stringValue = "PC" },
                ["updatedAt"] = new { stringValue = DateTime.UtcNow.ToString("O") }
            }
        };
        await SendPatchJsonAsync(url, token, payload);
    }

    private async Task UpsertCategoryDocumentAsync(string baseDocs, string token, CategoryItem cat)
    {
        string url = $"https://firestore.googleapis.com/v1/{baseDocs}/categories/{Uri.EscapeDataString(cat.Id)}";
        var payload = new
        {
            fields = new Dictionary<string, object>
            {
                ["id"] = new { stringValue = cat.Id },
                ["name"] = new { stringValue = cat.Name },
                ["icon"] = new { stringValue = cat.Icon ?? string.Empty },
                ["order"] = new { integerValue = cat.Order.ToString() },
                ["isArchived"] = new { booleanValue = cat.IsArchived },
                ["createdAt"] = new { stringValue = cat.CreatedAt }
            }
        };
        await SendPatchJsonAsync(url, token, payload);
    }

    private async Task UpsertActivityDocumentAsync(string baseDocs, string token, ActivityItem act)
    {
        string url = $"https://firestore.googleapis.com/v1/{baseDocs}/activities/{Uri.EscapeDataString(act.Id)}";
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
            ["lastModifiedBy"] = new { stringValue = "PC" }
        };

        if (!string.IsNullOrEmpty(act.ArchivedAt))
        {
            fields["archivedAt"] = new { stringValue = act.ArchivedAt };
        }

        await SendPatchJsonAsync(url, token, new { fields });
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
            HandleHttpFailure((int)resp.StatusCode, resp.ReasonPhrase, body, "GET_DOC");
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
            HandleHttpFailure((int)resp.StatusCode, resp.ReasonPhrase, body, "GET");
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
            HandleHttpFailure((int)resp.StatusCode, resp.ReasonPhrase, errBody, "POST");
            resp.EnsureSuccessStatusCode();
        }
    }

    private async Task SendPatchJsonAsync(string url, string token, object payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Patch, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await _httpClient.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            string errBody = await resp.Content.ReadAsStringAsync();
            HandleHttpFailure((int)resp.StatusCode, resp.ReasonPhrase, errBody, "PATCH");
            resp.EnsureSuccessStatusCode();
        }
    }

    private void HandleHttpFailure(int statusCode, string? reason, string body, string verb)
    {
        if (statusCode == 429)
        {
            _quotaBackoffUntilUtc = DateTime.UtcNow.AddMinutes(5);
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

    private void StartRealtimePollingLoop()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        _pollTimer = new PeriodicTimer(TimeSpan.FromSeconds(60));

        _ = Task.Run(async () =>
        {
            int tick = 0;
            try
            {
                while (await _pollTimer.WaitForNextTickAsync(_cts.Token))
                {
                    if (DateTime.UtcNow < _quotaBackoffUntilUtc) continue;

                    if (!_pendingToggles.IsEmpty && (DateTime.UtcNow - _lastLocalMutationUtc).TotalMilliseconds >= 350)
                    {
                        await FlushCoalescedTogglesAsync();
                    }
                    await FlushStructuralMutationsAsync();

                    tick++;
                    if (tick % 10 == 0)
                    {
                        await PullRemoteChangesAsync(seedIfEmpty: false, ignoreCooldown: false);
                    }
                    else
                    {
                        await PullCurrentMonthLogsOnlyAsync();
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
                await Task.Delay(1200);
                _quotaBackoffUntilUtc = DateTime.MinValue;
                await FlushCoalescedTogglesAsync();
                await FlushStructuralMutationsAsync();
                await PullCurrentMonthLogsOnlyAsync();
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
