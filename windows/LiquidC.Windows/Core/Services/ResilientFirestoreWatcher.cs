using System.Net.NetworkInformation;
using Google.Cloud.Firestore;
using Google.Cloud.Firestore.V1;
using Grpc.Core;
using LiquidC.Windows.Core.Models;
using Microsoft.Win32;

namespace LiquidC.Windows.Core.Services;

/// <summary>
/// Servicio de sincronización resiliente en tiempo real sobre Google.Cloud.Firestore (gRPC).
/// Soluciona los problemas estructurales en clientes de escritorio Windows:
/// 1. Inyecta el Firebase ID Token vía CallCredentials.FromInterceptor.
/// 2. Renueva proactivamente el token a los 50 minutos y reinicia los streams Listen() antes de que caigan a los 60 min.
/// 3. Escucha eventos de energía (Sleep/Resume de Windows 11) y cambios de red para reconectar automáticamente.
/// 4. Ejecuta mutaciones de actividad diaria de forma atómica con FieldValue.ArrayUnion / FieldValue.ArrayRemove.
/// </summary>
public sealed class ResilientFirestoreWatcher : IDisposable
{
    private readonly LocalCacheStore _cacheStore;
    private readonly FirebaseAuthRestService _authService;
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private LocalDeviceSettings _settings = new();
    private FirestoreDb? _firestoreDb;
    private FirestoreChangeListener? _categoriesListener;
    private FirestoreChangeListener? _activitiesListener;
    private FirestoreChangeListener? _logsListener;
    private PeriodicTimer? _proactiveTokenRefreshTimer;
    private CancellationTokenSource? _timerCts;

    public event Action<LocalCacheSnapshot>? RemoteSnapshotUpdated;
    public event Action<string>? SyncStatusChanged;

    public ResilientFirestoreWatcher(LocalCacheStore cacheStore, FirebaseAuthRestService authService)
    {
        _cacheStore = cacheStore;
        _authService = authService;

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
    }

    public async Task InitializeAndStartAsync(LocalDeviceSettings settings, LocalCacheSnapshot currentSnapshot)
    {
        _settings = settings;
        if (string.IsNullOrWhiteSpace(settings.FirebaseProjectId) ||
            string.IsNullOrWhiteSpace(settings.FirebaseApiKey))
        {
            SyncStatusChanged?.Invoke("Modo Local (Sin configurar Firebase)");
            return;
        }

        string? token = await _authService.GetValidIdTokenAsync(_settings, _cacheStore);
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(_authService.CurrentUid))
        {
            SyncStatusChanged?.Invoke("Modo Local (Sesión pendiente)");
            return;
        }

        await RebuildChannelAndListenersAsync(currentSnapshot);
        StartProactiveRefreshLoop();
    }

    public async Task EnqueueAndFlushMutationAsync(OfflineMutation mutation)
    {
        await _cacheStore.EnqueueMutationAsync(mutation);
        _ = Task.Run(FlushPendingMutationsAsync);
    }

    public async Task FlushPendingMutationsAsync()
    {
        if (_firestoreDb is null || string.IsNullOrEmpty(_authService.CurrentUid))
        {
            return;
        }

        await _syncLock.WaitAsync();
        try
        {
            List<OfflineMutation> queue = await _cacheStore.LoadMutationsAsync();
            if (queue.Count == 0)
            {
                return;
            }

            string uid = _authService.CurrentUid!;
            DocumentReference userRoot = _firestoreDb.Collection("users").Document(uid);
            var remaining = new List<OfflineMutation>();

            foreach (OfflineMutation item in queue)
            {
                try
                {
                    await ApplyMutationToFirestoreAsync(userRoot, item);
                }
                catch
                {
                    remaining.Add(item);
                }
            }

            await _cacheStore.SaveMutationsAsync(remaining);
            SyncStatusChanged?.Invoke(remaining.Count == 0 ? "Sincronizado en tiempo real" : $"Pendientes offline: {remaining.Count}");
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private static async Task ApplyMutationToFirestoreAsync(DocumentReference userRoot, OfflineMutation mutation)
    {
        switch (mutation.Type)
        {
            case MutationType.ToggleDayActivity:
                if (string.IsNullOrEmpty(mutation.YearMonth) ||
                    string.IsNullOrEmpty(mutation.DayKey) ||
                    string.IsNullOrEmpty(mutation.ActivityId))
                {
                    return;
                }

                string docId = $"logs_{mutation.YearMonth.Replace('-', '_')}";
                DocumentReference logRef = userRoot.Collection("activity_logs").Document(docId);

                // Escritura atómica por elemento usando FieldValue.ArrayUnion / ArrayRemove
                var dayDelta = new Dictionary<string, object>
                {
                    [mutation.DayKey] = mutation.IsCompleted
                        ? FieldValue.ArrayUnion(mutation.ActivityId)
                        : FieldValue.ArrayRemove(mutation.ActivityId)
                };

                var payload = new Dictionary<string, object>
                {
                    ["yearMonth"] = mutation.YearMonth,
                    ["days"] = dayDelta,
                    ["updatedAt"] = DateTime.UtcNow.ToString("O")
                };

                await logRef.SetAsync(payload, SetOptions.MergeAll);
                break;

            case MutationType.UpsertActivity:
                if (mutation.ActivityPayload is null) return;
                ActivityItem act = mutation.ActivityPayload;
                DocumentReference actRef = userRoot.Collection("activities").Document(act.Id);
                await actRef.SetAsync(new Dictionary<string, object?>
                {
                    ["id"] = act.Id,
                    ["categoryId"] = act.CategoryId,
                    ["name"] = act.Name,
                    ["order"] = act.Order,
                    ["hasDetail"] = act.HasDetail,
                    ["markdownContent"] = act.MarkdownContent,
                    ["attachments"] = act.Attachments.Select(a => new Dictionary<string, object>
                    {
                        ["name"] = a.Name,
                        ["url"] = a.Url,
                        ["type"] = a.Type
                    }).ToList(),
                    ["isArchived"] = act.IsArchived,
                    ["createdAt"] = act.CreatedAt,
                    ["archivedAt"] = act.ArchivedAt
                }, SetOptions.MergeAll);
                break;

            case MutationType.UpsertCategory:
                if (mutation.CategoryPayload is null) return;
                CategoryItem cat = mutation.CategoryPayload;
                DocumentReference catRef = userRoot.Collection("categories").Document(cat.Id);
                await catRef.SetAsync(new Dictionary<string, object>
                {
                    ["id"] = cat.Id,
                    ["name"] = cat.Name,
                    ["order"] = cat.Order,
                    ["isArchived"] = cat.IsArchived,
                    ["createdAt"] = cat.CreatedAt
                }, SetOptions.MergeAll);
                break;

            case MutationType.UpdateConfig:
                if (mutation.ConfigPayload is null) return;
                UserConfig cfg = mutation.ConfigPayload;
                DocumentReference cfgRef = userRoot.Collection("config").Document("main");
                await cfgRef.SetAsync(new Dictionary<string, object>
                {
                    ["firstUseDate"] = cfg.FirstUseDate,
                    ["dayRolloverHour"] = cfg.DayRolloverHour,
                    ["updatedAt"] = cfg.UpdatedAt
                }, SetOptions.MergeAll);
                break;
        }
    }

    private async Task RebuildChannelAndListenersAsync(LocalCacheSnapshot snapshot)
    {
        await StopListenersAsync();

        try
        {
            CallCredentials callCredentials = CallCredentials.FromInterceptor(async (_, metadata) =>
            {
                string? validToken = await _authService.GetValidIdTokenAsync(_settings, _cacheStore);
                if (!string.IsNullOrEmpty(validToken))
                {
                    metadata.Add("authorization", $"Bearer {validToken}");
                }
            });

            ChannelCredentials channelCredentials = ChannelCredentials.Create(new SslCredentials(), callCredentials);
            var builder = new FirestoreClientBuilder
            {
                ChannelCredentials = channelCredentials
            };

            _firestoreDb = await FirestoreDb.CreateAsync(_settings.FirebaseProjectId, builder.Build());
            string uid = _authService.CurrentUid!;
            DocumentReference userRoot = _firestoreDb.Collection("users").Document(uid);

            // Si la base en la nube está vacía por ser primera conexión, subir la semilla inicial
            QuerySnapshot existingCats = await userRoot.Collection("categories").Limit(1).GetSnapshotAsync();
            if (existingCats.Count == 0)
            {
                await SeedInitialRemoteDataAsync(userRoot, snapshot);
            }

            await FlushPendingMutationsAsync();

            // 1. Listener en tiempo real para Categorías
            _categoriesListener = userRoot.Collection("categories").Listen(querySnapshot =>
            {
                _ = HandleCategoriesSnapshotAsync(querySnapshot);
            });

            // 2. Listener en tiempo real para Actividades
            _activitiesListener = userRoot.Collection("activities").Listen(querySnapshot =>
            {
                _ = HandleActivitiesSnapshotAsync(querySnapshot);
            });

            // 3. Listener en tiempo real para los Documentos Mensuales (máximo 12 lecturas para un año entero)
            _logsListener = userRoot.Collection("activity_logs").Listen(querySnapshot =>
            {
                _ = HandleLogsSnapshotAsync(querySnapshot);
            });

            SyncStatusChanged?.Invoke("Sincronizado en tiempo real");
        }
        catch (Exception ex)
        {
            SyncStatusChanged?.Invoke($"Modo Offline ({ex.GetType().Name})");
        }
    }

    private static async Task SeedInitialRemoteDataAsync(DocumentReference userRoot, LocalCacheSnapshot snapshot)
    {
        WriteBatch batch = userRoot.Database.StartBatch();

        DocumentReference cfgRef = userRoot.Collection("config").Document("main");
        batch.Set(cfgRef, new Dictionary<string, object>
        {
            ["firstUseDate"] = snapshot.Config.FirstUseDate,
            ["dayRolloverHour"] = snapshot.Config.DayRolloverHour,
            ["updatedAt"] = DateTime.UtcNow.ToString("O")
        }, SetOptions.MergeAll);

        foreach (var cat in snapshot.Categories)
        {
            DocumentReference catRef = userRoot.Collection("categories").Document(cat.Id);
            batch.Set(catRef, new Dictionary<string, object>
            {
                ["id"] = cat.Id,
                ["name"] = cat.Name,
                ["order"] = cat.Order,
                ["isArchived"] = cat.IsArchived,
                ["createdAt"] = cat.CreatedAt
            }, SetOptions.MergeAll);
        }

        foreach (var act in snapshot.Activities)
        {
            DocumentReference actRef = userRoot.Collection("activities").Document(act.Id);
            batch.Set(actRef, new Dictionary<string, object?>
            {
                ["id"] = act.Id,
                ["categoryId"] = act.CategoryId,
                ["name"] = act.Name,
                ["order"] = act.Order,
                ["hasDetail"] = act.HasDetail,
                ["markdownContent"] = act.MarkdownContent,
                ["attachments"] = act.Attachments.Select(a => new Dictionary<string, object>
                {
                    ["name"] = a.Name,
                    ["url"] = a.Url,
                    ["type"] = a.Type
                }).ToList(),
                ["isArchived"] = act.IsArchived,
                ["createdAt"] = act.CreatedAt,
                ["archivedAt"] = act.ArchivedAt
            }, SetOptions.MergeAll);
        }

        await batch.CommitAsync();
    }

    private async Task HandleCategoriesSnapshotAsync(QuerySnapshot querySnapshot)
    {
        var snapshot = await _cacheStore.LoadSnapshotAsync();
        var list = new List<CategoryItem>();

        foreach (DocumentSnapshot doc in querySnapshot.Documents)
        {
            Dictionary<string, object> d = doc.ToDictionary();
            list.Add(new CategoryItem
            {
                Id = d.TryGetValue("id", out var id) ? id?.ToString() ?? doc.Id : doc.Id,
                Name = d.TryGetValue("name", out var n) ? n?.ToString() ?? "" : "",
                Order = d.TryGetValue("order", out var o) && Convert.ToInt32(o) is int ord ? ord : 1,
                IsArchived = d.TryGetValue("isArchived", out var ar) && ar is bool b && b,
                CreatedAt = d.TryGetValue("createdAt", out var c) ? c?.ToString() ?? "" : ""
            });
        }

        if (list.Count > 0)
        {
            snapshot.Categories = list.OrderBy(c => c.Order).ToList();
            await _cacheStore.SaveSnapshotAsync(snapshot);
            RemoteSnapshotUpdated?.Invoke(snapshot);
        }
    }

    private async Task HandleActivitiesSnapshotAsync(QuerySnapshot querySnapshot)
    {
        var snapshot = await _cacheStore.LoadSnapshotAsync();
        var list = new List<ActivityItem>();

        foreach (DocumentSnapshot doc in querySnapshot.Documents)
        {
            Dictionary<string, object> d = doc.ToDictionary();
            var attachments = new List<AttachmentItem>();
            if (d.TryGetValue("attachments", out var rawAtt) && rawAtt is IEnumerable<object> attEnum)
            {
                foreach (object item in attEnum)
                {
                    if (item is IDictionary<string, object> map)
                    {
                        attachments.Add(new AttachmentItem
                        {
                            Name = map.TryGetValue("name", out var an) ? an?.ToString() ?? "" : "",
                            Url = map.TryGetValue("url", out var au) ? au?.ToString() ?? "" : "",
                            Type = map.TryGetValue("type", out var at) ? at?.ToString() ?? "pdf" : "pdf"
                        });
                    }
                }
            }

            list.Add(new ActivityItem
            {
                Id = d.TryGetValue("id", out var id) ? id?.ToString() ?? doc.Id : doc.Id,
                CategoryId = d.TryGetValue("categoryId", out var cid) ? cid?.ToString() ?? "" : "",
                Name = d.TryGetValue("name", out var n) ? n?.ToString() ?? "" : "",
                Order = d.TryGetValue("order", out var o) && Convert.ToInt32(o) is int ord ? ord : 1,
                HasDetail = d.TryGetValue("hasDetail", out var hd) && hd is bool bh && bh,
                MarkdownContent = d.TryGetValue("markdownContent", out var md) ? md?.ToString() ?? "" : "",
                Attachments = attachments,
                IsArchived = d.TryGetValue("isArchived", out var ia) && ia is bool ba && ba,
                CreatedAt = d.TryGetValue("createdAt", out var ca) ? ca?.ToString() ?? "" : "",
                ArchivedAt = d.TryGetValue("archivedAt", out var aa) ? aa?.ToString() : null
            });
        }

        if (list.Count > 0)
        {
            snapshot.Activities = list.OrderBy(a => a.Order).ToList();
            await _cacheStore.SaveSnapshotAsync(snapshot);
            RemoteSnapshotUpdated?.Invoke(snapshot);
        }
    }

    private async Task HandleLogsSnapshotAsync(QuerySnapshot querySnapshot)
    {
        var snapshot = await _cacheStore.LoadSnapshotAsync();

        foreach (DocumentSnapshot doc in querySnapshot.Documents)
        {
            Dictionary<string, object> d = doc.ToDictionary();
            string yearMonth = d.TryGetValue("yearMonth", out var ym) && ym is not null
                ? ym.ToString()!
                : doc.Id.Replace("logs_", "").Replace('_', '-');

            var daysMap = new Dictionary<string, List<string>>();
            if (d.TryGetValue("days", out var rawDays) && rawDays is IDictionary<string, object> dict)
            {
                foreach (var kvp in dict)
                {
                    if (kvp.Value is IEnumerable<object> arr)
                    {
                        daysMap[kvp.Key] = arr
                            .Select(x => x?.ToString() ?? "")
                            .Where(s => !string.IsNullOrEmpty(s))
                            .Distinct()
                            .ToList();
                    }
                }
            }

            snapshot.MonthlyLogs[yearMonth] = new MonthlyActivityLog
            {
                YearMonth = yearMonth,
                Days = daysMap,
                UpdatedAt = d.TryGetValue("updatedAt", out var u) ? u?.ToString() ?? "" : ""
            };
        }

        await _cacheStore.SaveSnapshotAsync(snapshot);
        RemoteSnapshotUpdated?.Invoke(snapshot);
    }

    private void StartProactiveRefreshLoop()
    {
        _timerCts?.Cancel();
        _timerCts = new CancellationTokenSource();
        _proactiveTokenRefreshTimer = new PeriodicTimer(TimeSpan.FromMinutes(50));

        _ = Task.Run(async () =>
        {
            try
            {
                while (await _proactiveTokenRefreshTimer.WaitForNextTickAsync(_timerCts.Token))
                {
                    await _authService.GetValidIdTokenAsync(_settings, _cacheStore, forceRefresh: true);
                    var snapshot = await _cacheStore.LoadSnapshotAsync();
                    await RebuildChannelAndListenersAsync(snapshot);
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(2500);
                await _authService.GetValidIdTokenAsync(_settings, _cacheStore, forceRefresh: true);
                var snapshot = await _cacheStore.LoadSnapshotAsync();
                await RebuildChannelAndListenersAsync(snapshot);
            });
        }
    }

    private void OnNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (e.IsAvailable)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(1500);
                var snapshot = await _cacheStore.LoadSnapshotAsync();
                await RebuildChannelAndListenersAsync(snapshot);
            });
        }
    }

    private async Task StopListenersAsync()
    {
        try
        {
            if (_categoriesListener is not null) await _categoriesListener.StopAsync();
            if (_activitiesListener is not null) await _activitiesListener.StopAsync();
            if (_logsListener is not null) await _logsListener.StopAsync();
        }
        catch
        {
        }
        finally
        {
            _categoriesListener = null;
            _activitiesListener = null;
            _logsListener = null;
        }
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
        _timerCts?.Cancel();
        _proactiveTokenRefreshTimer?.Dispose();
    }
}
