using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using LiquidC.Windows.Core.Models;

namespace LiquidC.Windows.Core.Services;

/// <summary>
/// Motor de sincronización Cloud Firestore para Windows 11 basado en la API REST v1 oficial de Firestore
/// (`documents:commit` con transformaciones atómicas `appendMissingElements` / `removeAllFromArray`).
///
/// Ventajas críticas frente al SDK gRPC de servidor:
/// 1. 100% compatible con Firebase Auth ID Tokens de cliente (sin exigir Service Account JSON).
/// 2. Sin caídas silenciosas de canales HTTP/2 ni DLLs nativas de gRPC bloqueadas.
/// 3. Telemetría explícita en milisegundos, origen del último cambio ("Windows 11" vs "iOS 26") y estado en vivo.
/// </summary>
public sealed class ResilientFirestoreWatcher : IDisposable
{
    private readonly LocalCacheStore _cacheStore;
    private readonly FirebaseAuthRestService _authService;
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private LocalDeviceSettings _settings = new();
    private PeriodicTimer? _pollTimer;
    private CancellationTokenSource? _cts;

    public event Action<LocalCacheSnapshot>? RemoteSnapshotUpdated;
    public event Action<bool, string, string>? SyncTelemetryChanged; // (isOnline, statusLine, detailLine)

    public ResilientFirestoreWatcher(LocalCacheStore cacheStore, FirebaseAuthRestService authService)
    {
        _cacheStore = cacheStore;
        _authService = authService;

        NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
    }

    public async Task InitializeAndStartAsync(LocalDeviceSettings settings, LocalCacheSnapshot currentSnapshot)
    {
        _settings = settings;
        NotifyTelemetry(false, "Conectando a Firebase...", "Autenticando en liquidc-cuni");

        var (authOk, authErr) = await _authService.EnsureAuthenticatedAsync(_settings, _cacheStore);
        if (!authOk || string.IsNullOrEmpty(_authService.CurrentUid))
        {
            NotifyTelemetry(false, "Error de Auth Firebase", authErr ?? "Sin UID");
            return;
        }

        await PerformFullSyncCycleAsync(seedIfEmpty: true);
        StartRealtimePollingLoop();
    }

    public async Task EnqueueAndFlushMutationAsync(OfflineMutation mutation)
    {
        await _cacheStore.EnqueueMutationAsync(mutation);
        _ = Task.Run(async () =>
        {
            await FlushPendingMutationsAsync();
            await PullRemoteChangesAsync(seedIfEmpty: false);
        });
    }

    public async Task ForceSyncNowAsync()
    {
        NotifyTelemetry(true, "Sincronizando...", "Verificando cambios en liquidc-cuni");
        await PerformFullSyncCycleAsync(seedIfEmpty: true);
    }

    private async Task PerformFullSyncCycleAsync(bool seedIfEmpty)
    {
        await FlushPendingMutationsAsync();
        await PullRemoteChangesAsync(seedIfEmpty);
    }

    public async Task FlushPendingMutationsAsync()
    {
        await _syncLock.WaitAsync();
        try
        {
            List<OfflineMutation> queue = await _cacheStore.LoadMutationsAsync();
            if (queue.Count == 0)
            {
                return;
            }

            string? token = await _authService.GetValidIdTokenAsync(_settings, _cacheStore);
            string? uid = _authService.CurrentUid;
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(uid))
            {
                NotifyTelemetry(false, $"Offline ({queue.Count} en cola)", "Esperando token Firebase Auth");
                return;
            }

            string projectId = FirebaseAuthRestService.DefaultProjectId;
            var remaining = new List<OfflineMutation>();

            foreach (OfflineMutation item in queue)
            {
                try
                {
                    await ExecuteMutationRestAsync(projectId, uid, token, item);
                }
                catch (Exception ex)
                {
                    remaining.Add(item);
                    NotifyTelemetry(false, $"Error al subir ({remaining.Count} pend.)", ex.Message);
                }
            }

            await _cacheStore.SaveMutationsAsync(remaining);
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task ExecuteMutationRestAsync(string projectId, string uid, string token, OfflineMutation mutation)
    {
        string baseDocs = $"projects/{projectId}/databases/(default)/documents/users/{uid}";
        string commitUrl = $"https://firestore.googleapis.com/v1/projects/{projectId}/databases/(default)/documents:commit";

        switch (mutation.Type)
        {
            case MutationType.ToggleDayActivity:
                if (string.IsNullOrEmpty(mutation.YearMonth) ||
                    string.IsNullOrEmpty(mutation.DayKey) ||
                    string.IsNullOrEmpty(mutation.ActivityId))
                {
                    return;
                }

                string logDocId = $"logs_{mutation.YearMonth.Replace('-', '_')}";
                string logDocName = $"{baseDocs}/activity_logs/{logDocId}";
                string transformType = mutation.IsCompleted ? "appendMissingElements" : "removeAllFromArray";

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
                                    ["yearMonth"] = new { stringValue = mutation.YearMonth },
                                    ["lastModifiedBy"] = new { stringValue = "Windows 11" },
                                    ["updatedAt"] = new { stringValue = DateTime.UtcNow.ToString("O") }
                                }
                            },
                            updateMask = new
                            {
                                fieldPaths = new[] { "yearMonth", "lastModifiedBy", "updatedAt" }
                            },
                            updateTransforms = new object[]
                            {
                                new Dictionary<string, object>
                                {
                                    ["fieldPath"] = $"days.`{mutation.DayKey}`",
                                    [transformType] = new
                                    {
                                        values = new[]
                                        {
                                            new { stringValue = mutation.ActivityId }
                                        }
                                    }
                                }
                            }
                        }
                    }
                };

                await SendPostJsonAsync(commitUrl, token, commitPayload);
                break;

            case MutationType.UpsertActivity:
                if (mutation.ActivityPayload is null) return;
                ActivityItem act = mutation.ActivityPayload;
                await UpsertActivityDocumentAsync(baseDocs, token, act);
                break;

            case MutationType.UpsertCategory:
                if (mutation.CategoryPayload is null) return;
                CategoryItem cat = mutation.CategoryPayload;
                await UpsertCategoryDocumentAsync(baseDocs, token, cat);
                break;

            case MutationType.UpdateConfig:
                if (mutation.ConfigPayload is null) return;
                UserConfig cfg = mutation.ConfigPayload;
                await UpsertConfigDocumentAsync(baseDocs, token, cfg);
                break;
        }
    }

    private async Task PullRemoteChangesAsync(bool seedIfEmpty)
    {
        var sw = Stopwatch.StartNew();
        try
        {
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

            // 1. Leer Categorías
            using JsonDocument? catsJson = await GetJsonDocumentAsync($"{baseUrl}/categories?pageSize=100", token);
            if (catsJson is not null && catsJson.RootElement.TryGetProperty("documents", out JsonElement catDocs))
            {
                var parsedCats = ParseCategories(catDocs);
                if (parsedCats.Count > 0)
                {
                    snapshot.Categories = parsedCats.OrderBy(c => c.Order).ToList();
                }
            }
            else if (seedIfEmpty)
            {
                // Si la nube aún no tiene las categorías iniciales para este UID, sembrarlas ahora
                await SeedInitialDataToFirestoreAsync(baseDocs, token, snapshot);
            }

            // 2. Leer Actividades
            using JsonDocument? actsJson = await GetJsonDocumentAsync($"{baseUrl}/activities?pageSize=200", token);
            if (actsJson is not null && actsJson.RootElement.TryGetProperty("documents", out JsonElement actDocs))
            {
                var parsedActs = ParseActivities(actDocs);
                if (parsedActs.Count > 0)
                {
                    snapshot.Activities = parsedActs.OrderBy(a => a.Order).ToList();
                }
            }

            // 3. Leer Registros Mensuales (máximo 12 lecturas por año)
            string lastOrigin = "Cloud";
            using JsonDocument? logsJson = await GetJsonDocumentAsync($"{baseUrl}/activity_logs?pageSize=24", token);
            if (logsJson is not null && logsJson.RootElement.TryGetProperty("documents", out JsonElement logDocs))
            {
                var (parsedLogs, latestModifiedBy) = ParseMonthlyLogs(logDocs);
                foreach (var kvp in parsedLogs)
                {
                    snapshot.MonthlyLogs[kvp.Key] = kvp.Value;
                }
                if (!string.IsNullOrEmpty(latestModifiedBy))
                {
                    lastOrigin = latestModifiedBy;
                }
            }

            await _cacheStore.SaveSnapshotAsync(snapshot);
            RemoteSnapshotUpdated?.Invoke(snapshot);

            sw.Stop();
            NotifyTelemetry(
                true,
                $"Cloud OK · {sw.ElapsedMilliseconds} ms",
                $"UID {uid[..6]} · Últ. origen: {lastOrigin} ({DateTime.Now:HH:mm:ss})");
        }
        catch (Exception ex)
        {
            NotifyTelemetry(false, "Error de conexión Cloud", ex.Message);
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
                ["lastModifiedBy"] = new { stringValue = "Windows 11" },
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
            ["lastModifiedBy"] = new { stringValue = "Windows 11" }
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

    private static (Dictionary<string, MonthlyActivityLog> Logs, string LatestModifiedBy) ParseMonthlyLogs(JsonElement docsArray)
    {
        var result = new Dictionary<string, MonthlyActivityLog>();
        string latestOrigin = "Cloud";
        string latestTimestamp = "";

        foreach (JsonElement doc in docsArray.EnumerateArray())
        {
            if (!doc.TryGetProperty("fields", out JsonElement f)) continue;
            string docId = ExtractDocId(doc);
            string ym = GetString(f, "yearMonth", docId.Replace("logs_", "").Replace('_', '-'));
            string updatedAt = GetString(f, "updatedAt", "");
            string modifiedBy = GetString(f, "lastModifiedBy", "iOS / Cloud");

            if (string.CompareOrdinal(updatedAt, latestTimestamp) >= 0 && !string.IsNullOrEmpty(modifiedBy))
            {
                latestTimestamp = updatedAt;
                latestOrigin = modifiedBy;
            }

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

            result[ym] = new MonthlyActivityLog
            {
                YearMonth = ym,
                Days = daysMap,
                UpdatedAt = updatedAt
            };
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

    private async Task<JsonDocument?> GetJsonDocumentAsync(string url, string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await _httpClient.SendAsync(req);
        if (!resp.IsSuccessStatusCode) return null;
        string body = await resp.Content.ReadAsStringAsync();
        return JsonDocument.Parse(body);
    }

    private async Task SendPostJsonAsync(string url, string token, object payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await _httpClient.SendAsync(req);
        resp.EnsureSuccessStatusCode();
    }

    private async Task SendPatchJsonAsync(string url, string token, object payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Patch, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await _httpClient.SendAsync(req);
        resp.EnsureSuccessStatusCode();
    }

    private void StartRealtimePollingLoop()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        _pollTimer = new PeriodicTimer(TimeSpan.FromSeconds(5));

        _ = Task.Run(async () =>
        {
            try
            {
                while (await _pollTimer.WaitForNextTickAsync(_cts.Token))
                {
                    await PerformFullSyncCycleAsync(seedIfEmpty: false);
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
                await PerformFullSyncCycleAsync(seedIfEmpty: false);
            });
        }
    }

    private void NotifyTelemetry(bool isOnline, string status, string detail)
        => SyncTelemetryChanged?.Invoke(isOnline, status, detail);

    public void Dispose()
    {
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
        _cts?.Cancel();
        _pollTimer?.Dispose();
    }
}
