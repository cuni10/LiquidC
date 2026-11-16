using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LiquidC.Windows.Core.Models;
using LiquidC.Windows.Core.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace LiquidC.Windows.ViewModels;

public sealed class GridCellViewModel : ObservableObject
{
    private int _completedCount;
    private bool _isSelected;

    public DateOnly Date { get; init; }
    public string DateFormatted => Date.ToString("dd MMM");
    public bool IsFuture { get; init; }
    public bool IsToday { get; init; }
    public bool IsEditable { get; init; }

    public int CompletedCount
    {
        get => _completedCount;
        set
        {
            if (SetProperty(ref _completedCount, value))
            {
                NotifyBrushes();
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                NotifyBrushes();
            }
        }
    }

    public SolidColorBrush CellFillBrush => GetNeonLimeBrush(CompletedCount, IsFuture);
    public SolidColorBrush CellBorderBrush => IsSelected
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0)) // #B8F500
        : IsToday
            ? new SolidColorBrush(Color.FromArgb(140, 184, 245, 0))
            : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

    public void NotifyBrushes()
    {
        OnPropertyChanged(nameof(CellFillBrush));
        OnPropertyChanged(nameof(CellBorderBrush));
    }

    private static SolidColorBrush GetNeonLimeBrush(int count, bool isFuture)
    {
        if (isFuture)
        {
            return new SolidColorBrush(Color.FromArgb(90, 30, 33, 41));
        }

        return count switch
        {
            <= 0 => new SolidColorBrush(Color.FromArgb(255, 30, 33, 41)),    // #1E2129 surface-container-high
            1 => new SolidColorBrush(Color.FromArgb(77, 184, 245, 0)),       // 30% #B8F500
            2 => new SolidColorBrush(Color.FromArgb(140, 184, 245, 0)),      // 55% #B8F500
            3 => new SolidColorBrush(Color.FromArgb(204, 184, 245, 0)),      // 80% #B8F500
            _ => new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))       // 100% #B8F500
        };
    }
}

public sealed class GridWeekColumnViewModel
{
    public int WeekIndex { get; init; }
    public ObservableCollection<GridCellViewModel> Days { get; } = [];
}

public sealed class ActivityRowViewModel : ObservableObject
{
    private bool _isCompletedOnSelectedDate;
    private bool _canToggle = true;

    public required ActivityItem Model { get; init; }
    public string Id => Model.Id;
    public string Name => Model.Name;
    public bool HasDetail => Model.HasDetail || !string.IsNullOrWhiteSpace(Model.MarkdownContent) || Model.Attachments.Count > 0;
    public Visibility DetailButtonVisibility => HasDetail ? Visibility.Visible : Visibility.Collapsed;

    public bool IsCompletedOnSelectedDate
    {
        get => _isCompletedOnSelectedDate;
        set
        {
            if (SetProperty(ref _isCompletedOnSelectedDate, value))
            {
                OnPropertyChanged(nameof(CheckIndicatorFill));
                OnPropertyChanged(nameof(CheckIndicatorBorder));
                OnPropertyChanged(nameof(TitleForeground));
                OnPropertyChanged(nameof(CheckGlyphForeground));
            }
        }
    }

    public bool CanToggle
    {
        get => _canToggle;
        set => SetProperty(ref _canToggle, value);
    }

    public SolidColorBrush CheckIndicatorFill => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0)) // #B8F500
        : new SolidColorBrush(Color.FromArgb(255, 18, 19, 24)); // #121318 surface-container-low

    public SolidColorBrush CheckIndicatorBorder => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 52, 56, 68)); // #343844 outline

    public SolidColorBrush CheckGlyphForeground => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(255, 13, 14, 18)) // #0D0E12 on-primary
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

    public SolidColorBrush TitleForeground => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0)) // #B8F500
        : new SolidColorBrush(Color.FromArgb(255, 242, 244, 247)); // #F2F4F7 on-surface
}

public sealed class CategoryGroupViewModel : ObservableObject
{
    private bool _isFilterActive;

    public required CategoryItem Model { get; init; }
    public string Id => Model.Id;
    public string Name => Model.Name;
    public string UpperName => Model.Name.ToUpperInvariant();

    public string SolarIconPath => Id switch
    {
        "cat_fisica" => "M8.35 12.16L12.17 8.35M15.27 11.46L11.46 15.27 M12.57 20.57L8.38 20.57L3.43 15.62L3.43 11.43L7.62 11.43L12.57 16.38Z M20.57 12.57L16.38 12.57L11.43 7.62L11.43 3.43L15.62 3.43L20.57 8.38Z",
        "cat_pc" => "M15.5 9L17.67 12L15.5 15 M13.29 7.17L10.71 16.83 M8.5 9L6.33 12L8.5 15 M4 4H20V20H4Z",
        "cat_estudio" => "M6 2H18C19.1 2 20 2.9 20 4V20C20 21.1 19.1 22 18 22H6C4.9 22 4 21.1 4 20V4C4 2.9 4.9 2 6 2Z M9 2V11L11 9.5L13 11V2",
        _ => "M4 4H10V10H4Z M14 4H20V10H14Z M4 14H10V20H4Z M14 14H20V20H14Z"
    };

    public bool IsFilterActive
    {
        get => _isFilterActive;
        set
        {
            if (SetProperty(ref _isFilterActive, value))
            {
                OnPropertyChanged(nameof(HeaderForeground));
            }
        }
    }

    public SolidColorBrush HeaderForeground => IsFilterActive
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166)); // #9499A6 on-surface-variant

    public ObservableCollection<ActivityRowViewModel> Activities { get; } = [];
}

public sealed class DashboardViewModel : ObservableObject
{
    private readonly LocalCacheStore _cacheStore;
    private readonly FirebaseAuthRestService _authService;
    private readonly ResilientFirestoreWatcher _firestoreWatcher;
    private readonly FirebaseStorageRestService _storageService;
    private readonly DispatcherQueue _dispatcherQueue;

    private LocalCacheSnapshot _snapshot = new();
    private LocalDeviceSettings _deviceSettings = new();

    private bool _isLoggedIn;
    private string _loginErrorText = string.Empty;
    private DateOnly _selectedDate;
    private string? _activeCategoryFilterId;
    private string _syncStatusText = "PC · 0ms";
    private bool _isCloudOnline;
    private bool _isSelectedDateEditable = true;
    private ActivityItem? _inspectedActivity;

    public ObservableCollection<GridWeekColumnViewModel> GridColumns { get; } = [];
    public ObservableCollection<CategoryGroupViewModel> Column1Categories { get; } = [];
    public ObservableCollection<CategoryGroupViewModel> Column2And3Categories { get; } = [];
    public ObservableCollection<ActivityItem> ArchivedActivities { get; } = [];
    public ObservableCollection<string> SelectedDayReadOnlySummary { get; } = [];

    public bool IsLoggedIn
    {
        get => _isLoggedIn;
        set
        {
            if (SetProperty(ref _isLoggedIn, value))
            {
                OnPropertyChanged(nameof(LoginOverlayVisibility));
                OnPropertyChanged(nameof(WorkspaceVisibility));
            }
        }
    }

    public Visibility LoginOverlayVisibility => IsLoggedIn ? Visibility.Collapsed : Visibility.Visible;
    public Visibility WorkspaceVisibility => IsLoggedIn ? Visibility.Visible : Visibility.Collapsed;

    public string LoginErrorText
    {
        get => _loginErrorText;
        set => SetProperty(ref _loginErrorText, value);
    }

    public DateOnly SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (SetProperty(ref _selectedDate, value))
            {
                NotifyDaySelectorBrushes();
            }
        }
    }

    public string? ActiveCategoryFilterId
    {
        get => _activeCategoryFilterId;
        set
        {
            if (SetProperty(ref _activeCategoryFilterId, value))
            {
                NotifyRailBrushes();
            }
        }
    }

    public string SyncStatusText
    {
        get => _syncStatusText;
        set => SetProperty(ref _syncStatusText, value);
    }

    public bool IsCloudOnline
    {
        get => _isCloudOnline;
        set
        {
            if (SetProperty(ref _isCloudOnline, value))
            {
                OnPropertyChanged(nameof(SyncDotBrush));
            }
        }
    }

    public SolidColorBrush SyncDotBrush => IsCloudOnline
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0)) // #B8F500
        : new SolidColorBrush(Color.FromArgb(255, 245, 158, 11)); // #F59E0B

    // Brushes para el selector Hoy / Ayer en la Top Liquid Glass Bar
    public bool IsTodaySelected => SelectedDate == LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
    public bool IsYesterdaySelected => SelectedDate == LogicalDateService.GetLogicalYesterday(_snapshot.Config.DayRolloverHour);

    public SolidColorBrush TodayPillBackground => IsTodaySelected
        ? new SolidColorBrush(Color.FromArgb(255, 30, 33, 41)) // #1E2129 surface-container-high
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

    public SolidColorBrush TodayPillForeground => IsTodaySelected
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0)) // #B8F500
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));

    public SolidColorBrush YesterdayPillBackground => IsYesterdaySelected
        ? new SolidColorBrush(Color.FromArgb(255, 30, 33, 41))
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

    public SolidColorBrush YesterdayPillForeground => IsYesterdaySelected
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));

    // Brushes para el Left Liquid Glass Icon Rail
    public SolidColorBrush RailAllBackground => string.IsNullOrEmpty(ActiveCategoryFilterId)
        ? new SolidColorBrush(Color.FromArgb(38, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
    public SolidColorBrush RailAllForeground => string.IsNullOrEmpty(ActiveCategoryFilterId)
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));

    public SolidColorBrush RailFisicaBackground => ActiveCategoryFilterId == "cat_fisica"
        ? new SolidColorBrush(Color.FromArgb(38, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
    public SolidColorBrush RailFisicaForeground => ActiveCategoryFilterId == "cat_fisica"
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));

    public SolidColorBrush RailPcBackground => ActiveCategoryFilterId == "cat_pc"
        ? new SolidColorBrush(Color.FromArgb(38, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
    public SolidColorBrush RailPcForeground => ActiveCategoryFilterId == "cat_pc"
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));

    public SolidColorBrush RailEstudioBackground => ActiveCategoryFilterId == "cat_estudio"
        ? new SolidColorBrush(Color.FromArgb(38, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
    public SolidColorBrush RailEstudioForeground => ActiveCategoryFilterId == "cat_estudio"
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));

    public bool IsSelectedDateEditable
    {
        get => _isSelectedDateEditable;
        set => SetProperty(ref _isSelectedDateEditable, value);
    }

    public ActivityItem? InspectedActivity
    {
        get => _inspectedActivity;
        set
        {
            if (SetProperty(ref _inspectedActivity, value))
            {
                OnPropertyChanged(nameof(InspectorVisibility));
                OnPropertyChanged(nameof(InspectedActivityTitle));
                OnPropertyChanged(nameof(InspectedActivityMarkdown));
                OnPropertyChanged(nameof(InspectedActivityAttachments));
            }
        }
    }

    public Visibility InspectorVisibility => InspectedActivity is not null ? Visibility.Visible : Visibility.Collapsed;
    public string InspectedActivityTitle => InspectedActivity?.Name ?? string.Empty;
    public string InspectedActivityMarkdown => string.IsNullOrWhiteSpace(InspectedActivity?.MarkdownContent)
        ? "—"
        : InspectedActivity!.MarkdownContent;
    public List<AttachmentItem> InspectedActivityAttachments => InspectedActivity?.Attachments ?? [];

    public LocalDeviceSettings DeviceSettings => _deviceSettings;
    public LocalCacheStore CacheStore => _cacheStore;
    public FirebaseAuthRestService AuthService => _authService;
    public FirebaseStorageRestService StorageService => _storageService;
    public IReadOnlyList<CategoryItem> AllCategories => _snapshot.Categories;

    public DashboardViewModel(DispatcherQueue dispatcherQueue)
    {
        _dispatcherQueue = dispatcherQueue;
        _cacheStore = new LocalCacheStore();
        _authService = new FirebaseAuthRestService();
        _storageService = new FirebaseStorageRestService();
        _firestoreWatcher = new ResilientFirestoreWatcher(_cacheStore, _authService);

        SelectedDate = LogicalDateService.GetLogicalToday();

        _firestoreWatcher.SyncTelemetryChanged += (online, shortStatus) =>
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                IsCloudOnline = online;
                SyncStatusText = shortStatus;
            });
        };

        _firestoreWatcher.RemoteSnapshotUpdated += remoteSnapshot =>
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                _snapshot = remoteSnapshot;
                RebuildAllViewModels();
            });
        };
    }

    public async Task InitializeAsync()
    {
        _deviceSettings = await _cacheStore.LoadDeviceSettingsAsync();
        bool restored = await _authService.TryRestoreSessionAsync(_deviceSettings, _cacheStore);

        if (!restored)
        {
            _snapshot = await _cacheStore.ResetAndSeedCleanSnapshotAsync();
            IsLoggedIn = false;
            RebuildAllViewModels();
            return;
        }

        _snapshot = await _cacheStore.LoadSnapshotAsync();
        SelectedDate = LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
        IsLoggedIn = true;
        RebuildAllViewModels();

        _ = Task.Run(() => _firestoreWatcher.StartAuthenticatedSyncAsync(_deviceSettings));
    }

    public async Task<bool> LoginWithEmailPasswordAsync(string email, string password)
    {
        LoginErrorText = string.Empty;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            LoginErrorText = "Ingresá email y contraseña.";
            return false;
        }

        var (ok, err) = await _authService.SignInOrCreateAsync(email, password, _deviceSettings, _cacheStore);
        if (!ok)
        {
            LoginErrorText = err ?? "Error al iniciar sesión.";
            return false;
        }

        _snapshot = await _cacheStore.LoadSnapshotAsync();
        SelectedDate = LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
        IsLoggedIn = true;
        RebuildAllViewModels();

        _ = Task.Run(() => _firestoreWatcher.StartAuthenticatedSyncAsync(_deviceSettings));
        return true;
    }

    public async Task LogoutAndResetAsync()
    {
        _firestoreWatcher.StopSync();
        await _authService.SignOutAndResetAsync(_deviceSettings, _cacheStore);
        _snapshot = await _cacheStore.LoadSnapshotAsync();
        InspectedActivity = null;
        IsLoggedIn = false;
        RebuildAllViewModels();
    }

    public void SelectToday()
    {
        SelectedDate = LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
        RebuildAllViewModels();
    }

    public void SelectYesterday()
    {
        SelectedDate = LogicalDateService.GetLogicalYesterday(_snapshot.Config.DayRolloverHour);
        RebuildAllViewModels();
    }

    public void SelectGridDate(DateOnly date)
    {
        SelectedDate = date;
        RebuildAllViewModels();
    }

    public void OpenReadOnlyInspector(ActivityItem activity)
        => InspectedActivity = activity;

    public void CloseReadOnlyInspector()
        => InspectedActivity = null;

    public void ToggleCategoryFilter(string? categoryId)
    {
        if (string.IsNullOrEmpty(categoryId) || ActiveCategoryFilterId == categoryId)
        {
            ActiveCategoryFilterId = null;
        }
        else
        {
            ActiveCategoryFilterId = categoryId;
        }

        RebuildAllViewModels();
    }

    public async Task ForceCloudSyncAsync()
        => await _firestoreWatcher.ForceSyncNowAsync();

    /// <summary>
    /// Marca o desmarca una casilla al instante (0 ms) y la registra en el motor de coalescencia
    /// con debounce de 350 ms + barrera de época para evitar que se revierta al marcar rápido.
    /// </summary>
    public async Task ToggleActivityCompletionAsync(ActivityRowViewModel row)
    {
        int rollover = _snapshot.Config.DayRolloverHour;
        if (!LogicalDateService.IsEditable(SelectedDate, rollover))
        {
            return;
        }

        string ym = LogicalDateService.ToYearMonthKey(SelectedDate);
        string dayKey = LogicalDateService.ToDayKey(SelectedDate);

        if (!_snapshot.MonthlyLogs.TryGetValue(ym, out MonthlyActivityLog? monthLog))
        {
            monthLog = new MonthlyActivityLog { YearMonth = ym };
            _snapshot.MonthlyLogs[ym] = monthLog;
        }

        if (!monthLog.Days.TryGetValue(dayKey, out List<string>? dayActivities))
        {
            dayActivities = [];
            monthLog.Days[dayKey] = dayActivities;
        }

        bool newState;
        if (dayActivities.Contains(row.Id))
        {
            dayActivities.Remove(row.Id);
            newState = false;
        }
        else
        {
            dayActivities.Add(row.Id);
            newState = true;
        }

        monthLog.UpdatedAt = DateTime.UtcNow.ToString("O");

        row.IsCompletedOnSelectedDate = newState;
        UpdateSingleGridCellCount(SelectedDate);
        RefreshSelectedDaySummary();

        // Coalescencia en memoria (350 ms debounce) sin lanzar pulls competidores
        _firestoreWatcher.RegisterRapidToggle(ym, dayKey, row.Id, newState);
        await _cacheStore.SaveSnapshotAsync(_snapshot);
    }

    public async Task SaveOrUpdateActivityAsync(
        ActivityItem? existing,
        string name,
        string categoryId,
        string markdownContent,
        List<AttachmentItem> attachments)
    {
        ActivityItem target;
        if (existing is null)
        {
            int nextOrder = _snapshot.Activities.Where(a => a.CategoryId == categoryId).Select(a => a.Order).DefaultIfEmpty(0).Max() + 1;
            target = new ActivityItem
            {
                Id = $"act_{Guid.NewGuid():N}"[..16],
                CategoryId = categoryId,
                Name = name.Trim(),
                Order = nextOrder,
                MarkdownContent = markdownContent,
                Attachments = attachments,
                HasDetail = !string.IsNullOrWhiteSpace(markdownContent) || attachments.Count > 0,
                IsArchived = false,
                CreatedAt = DateTime.UtcNow.ToString("O")
            };
            _snapshot.Activities.Add(target);
        }
        else
        {
            target = existing;
            target.Name = name.Trim();
            target.CategoryId = categoryId;
            target.MarkdownContent = markdownContent;
            target.Attachments = attachments;
            target.HasDetail = !string.IsNullOrWhiteSpace(markdownContent) || attachments.Count > 0;
        }

        if (InspectedActivity?.Id == target.Id)
        {
            InspectedActivity = null;
            InspectedActivity = target;
        }

        RebuildAllViewModels();
        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertActivity,
            ActivityPayload = target
        });
    }

    public async Task SetActivityArchivedStateAsync(ActivityItem activity, bool isArchived)
    {
        activity.IsArchived = isArchived;
        activity.ArchivedAt = isArchived ? DateTime.UtcNow.ToString("O") : null;

        if (isArchived && InspectedActivity?.Id == activity.Id)
        {
            InspectedActivity = null;
        }

        RebuildAllViewModels();
        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertActivity,
            ActivityPayload = activity
        });
    }

    public async Task CreateCategoryAsync(string categoryName)
    {
        if (string.IsNullOrWhiteSpace(categoryName)) return;

        int nextOrder = _snapshot.Categories.Select(c => c.Order).DefaultIfEmpty(0).Max() + 1;
        var category = new CategoryItem
        {
            Id = $"cat_{Guid.NewGuid():N}"[..14],
            Name = categoryName.Trim(),
            Order = nextOrder,
            IsArchived = false,
            CreatedAt = DateTime.UtcNow.ToString("O")
        };

        _snapshot.Categories.Add(category);
        RebuildAllViewModels();

        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertCategory,
            CategoryPayload = category
        });
    }

    private void RebuildAllViewModels()
    {
        int rollover = _snapshot.Config.DayRolloverHour;
        DateOnly logicalToday = LogicalDateService.GetLogicalToday(rollover);

        IsSelectedDateEditable = LogicalDateService.IsEditable(SelectedDate, rollover);
        NotifyDaySelectorBrushes();
        NotifyRailBrushes();

        DateOnly firstUse = LogicalDateService.ParseDateOrToday(_snapshot.Config.FirstUseDate, rollover);
        IReadOnlyList<DateOnly> gridDates = LogicalDateService.GetProgressiveGridDates(firstUse, logicalToday);

        GridColumns.Clear();
        int weekIdx = 0;
        GridWeekColumnViewModel? currentColumn = null;

        foreach (DateOnly date in gridDates)
        {
            if (currentColumn is null || currentColumn.Days.Count == 7)
            {
                currentColumn = new GridWeekColumnViewModel { WeekIndex = weekIdx++ };
                GridColumns.Add(currentColumn);
            }

            int count = ComputeCompletedCountForDate(date, ActiveCategoryFilterId);
            currentColumn.Days.Add(new GridCellViewModel
            {
                Date = date,
                IsFuture = date > logicalToday,
                IsToday = date == logicalToday,
                IsEditable = LogicalDateService.IsEditable(date, rollover),
                CompletedCount = count,
                IsSelected = date == SelectedDate
            });
        }

        HashSet<string> completedOnSelected = GetCompletedActivityIdsForDate(SelectedDate);

        Column1Categories.Clear();
        Column2And3Categories.Clear();

        foreach (CategoryItem cat in _snapshot.Categories.Where(c => !c.IsArchived).OrderBy(c => c.Order))
        {
            if (!string.IsNullOrEmpty(ActiveCategoryFilterId) && ActiveCategoryFilterId != cat.Id)
            {
                continue;
            }

            var groupVm = new CategoryGroupViewModel
            {
                Model = cat,
                IsFilterActive = ActiveCategoryFilterId == cat.Id
            };

            foreach (ActivityItem act in _snapshot.Activities
                         .Where(a => a.CategoryId == cat.Id && !a.IsArchived)
                         .OrderBy(a => a.Order))
            {
                groupVm.Activities.Add(new ActivityRowViewModel
                {
                    Model = act,
                    IsCompletedOnSelectedDate = completedOnSelected.Contains(act.Id),
                    CanToggle = IsSelectedDateEditable
                });
            }

            if (cat.Id == "cat_fisica" || cat.Id == "cat_pc")
            {
                Column2And3Categories.Add(groupVm);
            }
            else
            {
                Column1Categories.Add(groupVm);
            }
        }

        ArchivedActivities.Clear();
        foreach (ActivityItem archived in _snapshot.Activities.Where(a => a.IsArchived).OrderBy(a => a.Name))
        {
            ArchivedActivities.Add(archived);
        }

        RefreshSelectedDaySummary();
    }

    private void NotifyDaySelectorBrushes()
    {
        OnPropertyChanged(nameof(IsTodaySelected));
        OnPropertyChanged(nameof(IsYesterdaySelected));
        OnPropertyChanged(nameof(TodayPillBackground));
        OnPropertyChanged(nameof(TodayPillForeground));
        OnPropertyChanged(nameof(YesterdayPillBackground));
        OnPropertyChanged(nameof(YesterdayPillForeground));
    }

    private void NotifyRailBrushes()
    {
        OnPropertyChanged(nameof(RailAllBackground));
        OnPropertyChanged(nameof(RailAllForeground));
        OnPropertyChanged(nameof(RailFisicaBackground));
        OnPropertyChanged(nameof(RailFisicaForeground));
        OnPropertyChanged(nameof(RailPcBackground));
        OnPropertyChanged(nameof(RailPcForeground));
        OnPropertyChanged(nameof(RailEstudioBackground));
        OnPropertyChanged(nameof(RailEstudioForeground));
    }

    private void UpdateSingleGridCellCount(DateOnly date)
    {
        foreach (GridWeekColumnViewModel col in GridColumns)
        {
            foreach (GridCellViewModel cell in col.Days)
            {
                if (cell.Date == date)
                {
                    cell.CompletedCount = ComputeCompletedCountForDate(date, ActiveCategoryFilterId);
                    return;
                }
            }
        }
    }

    private void RefreshSelectedDaySummary()
    {
        SelectedDayReadOnlySummary.Clear();
        HashSet<string> ids = GetCompletedActivityIdsForDate(SelectedDate);
        foreach (string id in ids)
        {
            string name = _snapshot.Activities.FirstOrDefault(a => a.Id == id)?.Name ?? id;
            SelectedDayReadOnlySummary.Add(name);
        }
    }

    private HashSet<string> GetCompletedActivityIdsForDate(DateOnly date)
    {
        string ym = LogicalDateService.ToYearMonthKey(date);
        string dayKey = LogicalDateService.ToDayKey(date);

        if (_snapshot.MonthlyLogs.TryGetValue(ym, out MonthlyActivityLog? log) &&
            log.Days.TryGetValue(dayKey, out List<string>? list))
        {
            return list.ToHashSet();
        }

        return [];
    }

    private int ComputeCompletedCountForDate(DateOnly date, string? categoryFilterId)
    {
        HashSet<string> completedIds = GetCompletedActivityIdsForDate(date);
        if (completedIds.Count == 0)
        {
            return 0;
        }

        if (string.IsNullOrEmpty(categoryFilterId))
        {
            return completedIds.Count;
        }

        HashSet<string> categoryActivityIds = _snapshot.Activities
            .Where(a => a.CategoryId == categoryFilterId)
            .Select(a => a.Id)
            .ToHashSet();

        return completedIds.Count(id => categoryActivityIds.Contains(id));
    }
}
