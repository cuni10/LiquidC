using System.Text.Json;
using LiquidC.Windows.Core.Models;

namespace LiquidC.Windows.Core.Services;

public sealed class LocalCacheStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _appDataFolder;
    private readonly string _cacheFilePath;
    private readonly string _mutationsFilePath;
    private readonly string _pendingTogglesFilePath;
    private readonly string _settingsFilePath;
    private readonly SemaphoreSlim _ioLock = new(1, 1);

    public LocalCacheStore()
    {
        _appDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LiquidC");
        Directory.CreateDirectory(_appDataFolder);

        _cacheFilePath = Path.Combine(_appDataFolder, "cache_snapshot.json");
        _mutationsFilePath = Path.Combine(_appDataFolder, "offline_mutations.json");
        _pendingTogglesFilePath = Path.Combine(_appDataFolder, "pending_toggles.json");
        _settingsFilePath = Path.Combine(_appDataFolder, "device_settings.json");
    }

    public async Task<LocalCacheSnapshot> ResetAndSeedCleanSnapshotAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            if (File.Exists(_mutationsFilePath))
            {
                File.Delete(_mutationsFilePath);
            }
            if (File.Exists(_pendingTogglesFilePath))
            {
                File.Delete(_pendingTogglesFilePath);
            }
            var seeded = await LoadSeedDataAsync();
            await SaveSnapshotInternalAsync(seeded);
            return seeded;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<LocalCacheSnapshot> LoadSnapshotAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            if (File.Exists(_cacheFilePath))
            {
                string json = await File.ReadAllTextAsync(_cacheFilePath);
                var snapshot = JsonSerializer.Deserialize<LocalCacheSnapshot>(json, JsonOptions);
                if (snapshot is not null && snapshot.Categories.Count > 0)
                {
                    return snapshot;
                }
            }

            var seeded = await LoadSeedDataAsync();
            await SaveSnapshotInternalAsync(seeded);
            return seeded;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveSnapshotAsync(LocalCacheSnapshot snapshot)
    {
        await _ioLock.WaitAsync();
        try
        {
            await SaveSnapshotInternalAsync(snapshot);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private async Task SaveSnapshotInternalAsync(LocalCacheSnapshot snapshot)
    {
        string tempPath = _cacheFilePath + ".tmp";
        string json = JsonSerializer.Serialize(snapshot, JsonOptions);
        await File.WriteAllTextAsync(tempPath, json);
        File.Move(tempPath, _cacheFilePath, overwrite: true);
    }

    public async Task<List<OfflineMutation>> LoadMutationsAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            if (!File.Exists(_mutationsFilePath))
            {
                return [];
            }

            string json = await File.ReadAllTextAsync(_mutationsFilePath);
            return JsonSerializer.Deserialize<List<OfflineMutation>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task EnqueueMutationAsync(OfflineMutation mutation)
    {
        await _ioLock.WaitAsync();
        try
        {
            List<OfflineMutation> list = [];
            if (File.Exists(_mutationsFilePath))
            {
                string existing = await File.ReadAllTextAsync(_mutationsFilePath);
                list = JsonSerializer.Deserialize<List<OfflineMutation>>(existing, JsonOptions) ?? [];
            }

            list.RemoveAll(existing =>
                existing.Type == mutation.Type &&
                ((mutation.Type == MutationType.UpsertActivity && existing.ActivityPayload?.Id == mutation.ActivityPayload?.Id) ||
                 (mutation.Type == MutationType.UpsertCategory && existing.CategoryPayload?.Id == mutation.CategoryPayload?.Id) ||
                 mutation.Type == MutationType.UpdateConfig));

            list.Add(mutation);
            string tempPath = _mutationsFilePath + ".tmp";
            string json = JsonSerializer.Serialize(list, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json);
            File.Move(tempPath, _mutationsFilePath, overwrite: true);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveMutationsAsync(List<OfflineMutation> mutations)
    {
        await _ioLock.WaitAsync();
        try
        {
            string tempPath = _mutationsFilePath + ".tmp";
            string json = JsonSerializer.Serialize(mutations, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json);
            File.Move(tempPath, _mutationsFilePath, overwrite: true);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<List<PendingToggleEntry>> LoadPendingTogglesAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            if (!File.Exists(_pendingTogglesFilePath))
            {
                return [];
            }

            string json = await File.ReadAllTextAsync(_pendingTogglesFilePath);
            return JsonSerializer.Deserialize<List<PendingToggleEntry>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SavePendingTogglesAsync(IEnumerable<PendingToggleEntry> pending)
    {
        await _ioLock.WaitAsync();
        try
        {
            string tempPath = _pendingTogglesFilePath + ".tmp";
            string json = JsonSerializer.Serialize(pending.ToList(), JsonOptions);
            await File.WriteAllTextAsync(tempPath, json);
            File.Move(tempPath, _pendingTogglesFilePath, overwrite: true);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<LocalDeviceSettings> LoadDeviceSettingsAsync()
    {
        await _ioLock.WaitAsync();
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                return new LocalDeviceSettings();
            }

            string json = await File.ReadAllTextAsync(_settingsFilePath);
            return JsonSerializer.Deserialize<LocalDeviceSettings>(json, JsonOptions) ?? new LocalDeviceSettings();
        }
        catch
        {
            return new LocalDeviceSettings();
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveDeviceSettingsAsync(LocalDeviceSettings settings)
    {
        await _ioLock.WaitAsync();
        try
        {
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            await File.WriteAllTextAsync(_settingsFilePath, json);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private static async Task<LocalCacheSnapshot> LoadSeedDataAsync()
    {
        string seedPath = Path.Combine(AppContext.BaseDirectory, "Seed", "initial_data.json");
        if (File.Exists(seedPath))
        {
            string seedJson = await File.ReadAllTextAsync(seedPath);
            var seedDoc = JsonSerializer.Deserialize<LocalCacheSnapshot>(seedJson, JsonOptions);
            if (seedDoc is not null)
            {
                seedDoc.Config.FirstUseDate = LogicalDateService.GetLogicalToday().ToString("yyyy-MM-dd");
                return seedDoc;
            }
        }

        return new LocalCacheSnapshot
        {
            Config = new UserConfig
            {
                FirstUseDate = LogicalDateService.GetLogicalToday().ToString("yyyy-MM-dd"),
                DayRolloverHour = 4
            }
        };
    }
}
