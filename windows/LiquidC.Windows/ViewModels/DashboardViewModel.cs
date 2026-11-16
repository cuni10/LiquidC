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
    private double _weekOpacity = 1.0;
    private double _cellSize = 22.0;

    public DateOnly Date { get; init; }
    public string DateFormatted => Date.ToString("dddd dd MMM");
    public bool IsFuture { get; init; }
    public bool IsToday { get; init; }
    public bool IsEditable { get; init; }

    public double WeekOpacity
    {
        get => _weekOpacity;
        set
        {
            if (SetProperty(ref _weekOpacity, value))
            {
                OnPropertyChanged(nameof(CellOpacity));
            }
        }
    }

    public double CellSize
    {
        get => _cellSize;
        set => SetProperty(ref _cellSize, value);
    }

    public double CellOpacity => IsSelected ? Math.Max(WeekOpacity, 0.92) : WeekOpacity;

    /// <summary>
    /// Inicial del día de la semana para mostrar en cada casilla de la grilla (L, M, X, J, V, S, D).
    /// </summary>
    public string DayLetter => Date.DayOfWeek switch
    {
        DayOfWeek.Monday => "L",
        DayOfWeek.Tuesday => "M",
        DayOfWeek.Wednesday => "X",
        DayOfWeek.Thursday => "J",
        DayOfWeek.Friday => "V",
        DayOfWeek.Saturday => "S",
        DayOfWeek.Sunday => "D",
        _ => ""
    };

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
                OnPropertyChanged(nameof(CellOpacity));
                NotifyBrushes();
            }
        }
    }

    public SolidColorBrush CellFillBrush => GetNeonLimeBrush(CompletedCount, IsFuture);
    public SolidColorBrush CellBorderBrush => IsSelected
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0)) // #B8F500
        : IsToday
            ? new SolidColorBrush(Color.FromArgb(145, 184, 245, 0))
            : IsFuture
                ? new SolidColorBrush(Color.FromArgb(0, 0, 0, 0))
                : new SolidColorBrush(Color.FromArgb(18, 255, 255, 255));

    public SolidColorBrush DayLetterForeground
    {
        get
        {
            if (IsFuture)
                return new SolidColorBrush(Color.FromArgb(72, 148, 153, 166));
            if (CompletedCount >= 2)
                return new SolidColorBrush(Color.FromArgb(235, 13, 14, 18)); // #0D0E12 oscuro sobre verde intenso
            if (CompletedCount == 1)
                return new SolidColorBrush(Color.FromArgb(235, 242, 244, 247));
            return new SolidColorBrush(Color.FromArgb(160, 148, 153, 166));
        }
    }

    public void NotifyBrushes()
    {
        OnPropertyChanged(nameof(CellFillBrush));
        OnPropertyChanged(nameof(CellBorderBrush));
        OnPropertyChanged(nameof(DayLetterForeground));
    }

    private static SolidColorBrush GetNeonLimeBrush(int count, bool isFuture)
    {
        if (isFuture)
        {
            return new SolidColorBrush(Color.FromArgb(105, 30, 33, 41));
        }

        return count switch
        {
            <= 0 => new SolidColorBrush(Color.FromArgb(255, 44, 48, 61)),    // #2C303D visible suave
            1 => new SolidColorBrush(Color.FromArgb(90, 184, 245, 0)),       // 35% #B8F500
            2 => new SolidColorBrush(Color.FromArgb(148, 184, 245, 0)),      // 58% #B8F500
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
                OnPropertyChanged(nameof(CheckMarkVisibility));
            }
        }
    }

    public bool CanToggle
    {
        get => _canToggle;
        set => SetProperty(ref _canToggle, value);
    }

    public Visibility CheckMarkVisibility => IsCompletedOnSelectedDate ? Visibility.Visible : Visibility.Collapsed;

    public SolidColorBrush CheckIndicatorFill => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0)) // #B8F500
        : new SolidColorBrush(Color.FromArgb(255, 18, 19, 24)); // #121318

    public SolidColorBrush CheckIndicatorBorder => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)) // Sin borde sobre relleno sólido para eliminar costuras en esquinas
        : new SolidColorBrush(Color.FromArgb(255, 52, 56, 68)); // #343844

    public SolidColorBrush TitleForeground => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 242, 244, 247));
}

public sealed class CategoryGroupViewModel : ObservableObject
{
    private bool _isFilterActive;

    public required CategoryItem Model { get; init; }
    public string Id => Model.Id;
    public string Name => Model.Name;
    public string UpperName => Model.Name.ToUpperInvariant();

    /// <summary>
    /// Rutas vectoriales curvas exactas de Solar Icons (https://solar-icons.dev/) en lienzo 24x24.
    /// </summary>
    public string SolarIconPath => Id switch
    {
        "cat_fisica" => "M8.3536 12.1646L12.166 8.3522 M15.27 11.4563L11.4573 15.2685 M12.5684 20.5684C11.6642 21.4726 11.2121 21.9247 10.6601 21.9892C10.5368 22.0036 10.4123 22.0036 10.2891 21.9892C9.737 21.9247 9.2849 21.4726 8.3807 20.5684L3.4316 15.6193C2.5274 14.7151 2.0753 14.263 2.0108 13.7109C1.9964 13.5877 1.9964 13.4632 2.0108 13.3399C2.0753 12.7879 2.5274 12.3358 3.4316 11.4316C4.3358 10.5274 4.7879 10.0753 5.3399 10.0108C5.4632 9.9964 5.5877 9.9964 5.7109 10.0108C6.263 10.0753 6.7151 10.5274 7.6193 11.4316L12.5684 16.3807C13.4726 17.2849 13.9247 17.737 13.9892 18.2891C14.0036 18.4123 14.0036 18.5368 13.9892 18.6601C13.9247 19.2121 13.4726 19.6642 12.5684 20.5684Z M20.5684 12.5684C19.6642 13.4726 19.2121 13.9247 18.6601 13.9892C18.5368 14.0036 18.4123 14.0036 18.2891 13.9892C17.737 13.9247 17.2849 13.4726 16.3807 12.5684L11.4316 7.6193C10.5274 6.7151 10.0753 6.263 10.0108 5.7109C9.9964 5.5877 9.9964 5.4632 10.0108 5.3399C10.0753 4.7879 10.5274 4.3358 11.4316 3.4316C12.3358 2.5274 12.7879 2.0753 13.3399 2.0108C13.4632 1.9964 13.5877 1.9964 13.7109 2.0108C14.263 2.0753 14.7151 2.5274 15.6193 3.4316L20.5684 8.3807C21.4726 9.2849 21.9247 9.737 21.9892 10.2891C22.0036 10.4123 22.0036 10.5368 21.9892 10.6601C21.9247 11.2121 21.4726 11.6642 20.5684 12.5684Z",
        "cat_pc" => "M15.5 9L15.6716 9.1716C17.0049 10.5049 17.6716 11.1716 17.6716 12C17.6716 12.8284 17.0049 13.4951 15.6716 14.8284L15.5 15 M13.2939 7.1704L11.9998 12L10.7058 16.8296 M8.4997 9L8.3281 9.1716C6.9948 10.5049 6.3281 11.1716 6.3281 12C6.3281 12.8284 6.9948 13.4951 8.3281 14.8284L8.4997 15 M12 22C7.286 22 4.9289 22 3.4645 20.5355C2 19.0711 2 16.714 2 12C2 7.286 2 4.9289 3.4645 3.4645C4.9289 2 7.286 2 12 2C16.714 2 19.0711 2 20.5355 3.4645C22 4.9289 22 7.286 22 12C22 16.714 22 19.0711 20.5355 20.5355C19.0711 22 16.714 22 12 22Z",
        "cat_estudio" => "M10 22H14C16.8284 22 18.2426 22 19.1213 21.1213C20 20.2426 20 18.8284 20 16V8C20 5.1716 20 3.7574 19.1213 2.8787C18.2426 2 16.8284 2 14 2H10C7.1716 2 5.7574 2 4.8787 2.8787C4 3.7574 4 5.1716 4 8V16C4 18.8284 4 20.2426 4.8787 21.1213C5.7574 22 7.1716 22 10 22Z M9 2.5V11L11 9.5L13 11V2.5",
        _ => "M6.5 10.5C4.2909 10.5 2.5 8.7091 2.5 6.5C2.5 4.2909 4.2909 2.5 6.5 2.5C8.7091 2.5 10.5 4.2909 10.5 6.5C10.5 8.7091 8.7091 10.5 6.5 10.5Z M17.5 21.5C15.2909 21.5 13.5 19.7091 13.5 17.5C13.5 15.2909 15.2909 13.5 17.5 13.5C19.7091 13.5 21.5 15.2909 21.5 17.5C21.5 19.7091 19.7091 21.5 17.5 21.5Z"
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
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));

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
    private string _syncStatusText = "Offline";
    private bool _isCloudOnline;
    private bool _isSelectedDateEditable = true;
    private ActivityItem? _inspectedActivity;
    private double _currentGridCellSize = 22.0;

    public ObservableCollection<GridWeekColumnViewModel> GridColumns { get; } = [];
    public ObservableCollection<CategoryGroupViewModel> Column1Categories { get; } = [];
    public ObservableCollection<CategoryGroupViewModel> Column2Categories { get; } = [];
    public ObservableCollection<CategoryGroupViewModel> Column3Categories { get; } = [];
    public ObservableCollection<ActivityItem> ArchivedActivities { get; } = [];
    public ObservableCollection<string> SelectedDayReadOnlySummary { get; } = [];

    public event Action? BentoLayoutInvalidated;

    public Visibility Column2Visibility => Column2Categories.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility Column3Visibility => Column3Categories.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public bool HasColumn2 => Column2Categories.Count > 0;
    public bool HasColumn3 => Column3Categories.Count > 0;
    public string CurrentUserEmailDisplay => string.IsNullOrWhiteSpace(_authService.CurrentEmail)
        ? "cuticraft@gmail.com"
        : _authService.CurrentEmail;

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

    /// <summary>
    /// Punto verde (#B8F500) cuando la sincronización está bien, o rojo (#EF4444) cuando no.
    /// </summary>
    public SolidColorBrush SyncDotBrush => IsCloudOnline
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))   // #B8F500 Verde
        : new SolidColorBrush(Color.FromArgb(255, 239, 68, 68));   // #EF4444 Rojo

    public bool IsTodaySelected => SelectedDate == LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
    public bool IsYesterdaySelected => SelectedDate == LogicalDateService.GetLogicalYesterday(_snapshot.Config.DayRolloverHour);

    public SolidColorBrush TodayPillBackground => IsTodaySelected
        ? new SolidColorBrush(Color.FromArgb(255, 30, 33, 41))
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

    public SolidColorBrush TodayPillForeground => IsTodaySelected
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));

    public SolidColorBrush YesterdayPillBackground => IsYesterdaySelected
        ? new SolidColorBrush(Color.FromArgb(255, 30, 33, 41))
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

    public SolidColorBrush YesterdayPillForeground => IsYesterdaySelected
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));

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

    public void UpdateActivityGridSizing(double availableWidth)
    {
        if (availableWidth <= 40) return;

        int cols = Math.Max(1, GridColumns.Count);
        double newSize = cols <= 12
            ? Math.Clamp(Math.Floor((availableWidth - (cols - 1) * 4.0) / cols), 15.0, 26.0)
            : 22.0;

        _currentGridCellSize = newSize;

        foreach (GridWeekColumnViewModel col in GridColumns)
        {
            foreach (GridCellViewModel cell in col.Days)
            {
                cell.CellSize = newSize;
            }
        }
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
                IsSelected = date == SelectedDate,
                CellSize = _currentGridCellSize
            });
        }

        // Opacidad progresiva: semanas más lejanas (izquierda) muy tenues (0.20) hasta semana actual (1.00)
        int totalWeeks = GridColumns.Count;
        for (int i = 0; i < totalWeeks; i++)
        {
            double t = totalWeeks <= 1 ? 1.0 : (double)i / (totalWeeks - 1);
            double weekOpacity = 0.20 + 0.80 * Math.Pow(t, 1.35);
            foreach (GridCellViewModel cell in GridColumns[i].Days)
            {
                cell.WeekOpacity = weekOpacity;
            }
        }

        HashSet<string> completedOnSelected = GetCompletedActivityIdsForDate(SelectedDate);

        Column1Categories.Clear();
        Column2Categories.Clear();
        Column3Categories.Clear();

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

            if (cat.Id == "cat_fisica")
            {
                Column2Categories.Add(groupVm);
            }
            else if (cat.Id == "cat_pc")
            {
                Column3Categories.Add(groupVm);
            }
            else
            {
                Column1Categories.Add(groupVm);
            }
        }

        OnPropertyChanged(nameof(Column2Visibility));
        OnPropertyChanged(nameof(Column3Visibility));

        ArchivedActivities.Clear();
        foreach (ActivityItem archived in _snapshot.Activities.Where(a => a.IsArchived).OrderBy(a => a.Name))
        {
            ArchivedActivities.Add(archived);
        }

        RefreshSelectedDaySummary();
        BentoLayoutInvalidated?.Invoke();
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
