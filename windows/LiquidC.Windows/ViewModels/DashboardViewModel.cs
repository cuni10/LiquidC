using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LiquidC.Windows.Core.Models;
using LiquidC.Windows.Core.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace LiquidC.Windows.ViewModels;

public sealed class GridCellViewModel : ObservableObject
{
    private int _completedCount;
    private bool _isSelected;

    public DateOnly Date { get; init; }
    public string DateFormatted => Date.ToString("dd MMM yyyy");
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
        ? new SolidColorBrush(Color.FromArgb(255, 204, 255, 17)) // #ccff11
        : IsToday
            ? new SolidColorBrush(Color.FromArgb(180, 204, 255, 17))
            : new SolidColorBrush(Color.FromArgb(255, 32, 32, 40));

    public void NotifyBrushes()
    {
        OnPropertyChanged(nameof(CellFillBrush));
        OnPropertyChanged(nameof(CellBorderBrush));
    }

    private static SolidColorBrush GetNeonLimeBrush(int count, bool isFuture)
    {
        if (isFuture)
        {
            return new SolidColorBrush(Color.FromArgb(90, 14, 14, 18));
        }

        return count switch
        {
            <= 0 => new SolidColorBrush(Color.FromArgb(255, 20, 20, 26)),     // Vacío (#14141A)
            1 => new SolidColorBrush(Color.FromArgb(77, 204, 255, 17)),       // 30% #ccff11
            2 => new SolidColorBrush(Color.FromArgb(140, 204, 255, 17)),      // 55% #ccff11
            3 => new SolidColorBrush(Color.FromArgb(204, 204, 255, 17)),      // 80% #ccff11
            _ => new SolidColorBrush(Color.FromArgb(255, 204, 255, 17))       // 100% #ccff11 sólido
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
    public bool IsArchived => Model.IsArchived;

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
            }
        }
    }

    public bool CanToggle
    {
        get => _canToggle;
        set => SetProperty(ref _canToggle, value);
    }

    public SolidColorBrush CheckIndicatorFill => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(255, 204, 255, 17)) // #ccff11
        : new SolidColorBrush(Color.FromArgb(255, 22, 22, 28));

    public SolidColorBrush CheckIndicatorBorder => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(255, 204, 255, 17))
        : new SolidColorBrush(Color.FromArgb(255, 52, 52, 64));

    public SolidColorBrush TitleForeground => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(255, 204, 255, 17))
        : new SolidColorBrush(Color.FromArgb(255, 242, 242, 247));
}

public sealed class CategoryGroupViewModel : ObservableObject
{
    private bool _isFilterActive;

    public required CategoryItem Model { get; init; }
    public string Id => Model.Id;
    public string Name => Model.Name;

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
        ? new SolidColorBrush(Color.FromArgb(255, 204, 255, 17))
        : new SolidColorBrush(Color.FromArgb(255, 170, 170, 184));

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

    private DateOnly _selectedDate;
    private string? _activeCategoryFilterId;
    private string _activeCategoryFilterLabel = "Vista Global";
    private string _syncStatusText = "Cargando caché local...";
    private string _selectedDateBannerText = "Hoy (Corte 04:00 AM)";
    private bool _isSelectedDateEditable = true;
    private bool _showArchivedSection;

    public ObservableCollection<GridWeekColumnViewModel> GridColumns { get; } = [];
    public ObservableCollection<CategoryGroupViewModel> CategoryGroups { get; } = [];
    public ObservableCollection<ActivityItem> ArchivedActivities { get; } = [];
    public ObservableCollection<string> SelectedDayReadOnlySummary { get; } = [];

    public DateOnly SelectedDate
    {
        get => _selectedDate;
        set => SetProperty(ref _selectedDate, value);
    }

    public string? ActiveCategoryFilterId
    {
        get => _activeCategoryFilterId;
        set => SetProperty(ref _activeCategoryFilterId, value);
    }

    public string ActiveCategoryFilterLabel
    {
        get => _activeCategoryFilterLabel;
        set => SetProperty(ref _activeCategoryFilterLabel, value);
    }

    public string SyncStatusText
    {
        get => _syncStatusText;
        set => SetProperty(ref _syncStatusText, value);
    }

    public string SelectedDateBannerText
    {
        get => _selectedDateBannerText;
        set => SetProperty(ref _selectedDateBannerText, value);
    }

    public bool IsSelectedDateEditable
    {
        get => _isSelectedDateEditable;
        set => SetProperty(ref _isSelectedDateEditable, value);
    }

    public bool ShowArchivedSection
    {
        get => _showArchivedSection;
        set => SetProperty(ref _showArchivedSection, value);
    }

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

        _firestoreWatcher.SyncStatusChanged += status =>
        {
            _dispatcherQueue.TryEnqueue(() => SyncStatusText = status);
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
        _snapshot = await _cacheStore.LoadSnapshotAsync();
        SelectedDate = LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);

        RebuildAllViewModels();
        SyncStatusText = "Caché local activa (0 ms)";

        _ = Task.Run(() => _firestoreWatcher.InitializeAndStartAsync(_deviceSettings, _snapshot));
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

    public void ToggleCategoryFilter(string? categoryId)
    {
        if (string.IsNullOrEmpty(categoryId) || ActiveCategoryFilterId == categoryId)
        {
            ActiveCategoryFilterId = null;
            ActiveCategoryFilterLabel = "Vista Global";
        }
        else
        {
            ActiveCategoryFilterId = categoryId;
            string catName = _snapshot.Categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "Categoría";
            ActiveCategoryFilterLabel = $"Filtro: {catName}";
        }

        RebuildAllViewModels();
    }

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

        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.ToggleDayActivity,
            YearMonth = ym,
            DayKey = dayKey,
            ActivityId = row.Id,
            IsCompleted = newState
        });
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

    public async Task ReconnectFirebaseAsync()
    {
        await _firestoreWatcher.InitializeAndStartAsync(_deviceSettings, _snapshot);
    }

    private void RebuildAllViewModels()
    {
        int rollover = _snapshot.Config.DayRolloverHour;
        DateOnly logicalToday = LogicalDateService.GetLogicalToday(rollover);
        DateOnly logicalYesterday = LogicalDateService.GetLogicalYesterday(rollover);

        IsSelectedDateEditable = LogicalDateService.IsEditable(SelectedDate, rollover);
        if (SelectedDate == logicalToday)
        {
            SelectedDateBannerText = "Hoy · Editable (Corte 04:00 AM)";
        }
        else if (SelectedDate == logicalYesterday)
        {
            SelectedDateBannerText = $"Ayer ({SelectedDate:dd MMM}) · Editable";
        }
        else
        {
            SelectedDateBannerText = $"Historial ({SelectedDate:dd MMM yyyy}) · Solo lectura";
        }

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
        CategoryGroups.Clear();

        foreach (CategoryItem cat in _snapshot.Categories.Where(c => !c.IsArchived).OrderBy(c => c.Order))
        {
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

            CategoryGroups.Add(groupVm);
        }

        ArchivedActivities.Clear();
        foreach (ActivityItem archived in _snapshot.Activities.Where(a => a.IsArchived).OrderBy(a => a.Name))
        {
            ArchivedActivities.Add(archived);
        }

        RefreshSelectedDaySummary();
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
