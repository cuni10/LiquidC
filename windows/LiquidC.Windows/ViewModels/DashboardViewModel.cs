using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LiquidC.Windows.Core.Models;
using LiquidC.Windows.Core.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace LiquidC.Windows.ViewModels;

public sealed record SolarIconOption(string Key, string Label, string PathData);

/// <summary>
/// Registro central de trazos vectoriales oficiales de Solar Icons (24x24) compartido entre menú lateral,
/// tarjetas de categorías y selector de creación de categorías.
/// </summary>
public static class SolarCategoryIcons
{
    public static IReadOnlyList<SolarIconOption> Options { get; } =
    [
        new("widget", "General", "M6.5 10.5C4.29086 10.5 2.5 8.70914 2.5 6.5C2.5 4.29086 4.29086 2.5 6.5 2.5C8.70914 2.5 10.5 4.29086 10.5 6.5C10.5 8.70914 8.70914 10.5 6.5 10.5Z M17.5 21.5C15.2909 21.5 13.5 19.7091 13.5 17.5C13.5 15.2909 15.2909 13.5 17.5 13.5C19.7091 13.5 21.5 15.2909 21.5 17.5C21.5 19.7091 19.7091 21.5 17.5 21.5Z M6.5 21.5C8.38562 21.5 9.32843 21.5 9.91421 20.9142C10.5 20.3284 10.5 19.3856 10.5 17.5C10.5 15.6144 10.5 14.6716 9.91421 14.0858C9.32843 13.5 8.38562 13.5 6.5 13.5C4.61438 13.5 3.67157 13.5 3.08579 14.0858C2.5 14.6716 2.5 15.6144 2.5 17.5C2.5 19.3856 2.5 20.3284 3.08579 20.9142C3.67157 21.5 4.61438 21.5 6.5 21.5Z M17.5 10.5C19.3856 10.5 20.3284 10.5 20.9142 9.91421C21.5 9.32843 21.5 8.38562 21.5 6.5C21.5 4.61438 21.5 3.67157 20.9142 3.08579C20.3284 2.5 19.3856 2.5 17.5 2.5C15.6144 2.5 14.6716 2.5 14.0858 3.08579C13.5 3.67157 13.5 4.61438 13.5 6.5C13.5 8.38562 13.5 9.32843 14.0858 9.91421C14.6716 10.5 15.6144 10.5 17.5 10.5Z"),
        new("dumbbell", "Física", "M8.35363 12.1646L12.166 8.35225 M15.27 11.4563L11.4573 15.2685 M12.5684 20.5684C11.6642 21.4726 11.2121 21.9247 10.6601 21.9892C10.5368 22.0036 10.4123 22.0036 10.2891 21.9892C9.73699 21.9247 9.28489 21.4726 8.3807 20.5684L3.43157 15.6193C2.52737 14.7151 2.07528 14.263 2.0108 13.7109C1.9964 13.5877 1.9964 13.4632 2.0108 13.3399C2.07528 12.7879 2.52737 12.3358 3.43156 11.4316C4.33575 10.5274 4.78785 10.0753 5.33994 10.0108C5.46318 9.9964 5.58768 9.9964 5.71092 10.0108C6.26301 10.0753 6.71511 10.5274 7.6193 11.4316L12.5684 16.3807C13.4726 17.2849 13.9247 17.737 13.9892 18.2891C14.0036 18.4123 14.0036 18.5368 13.9892 18.6601C13.9247 19.2121 13.4726 19.6642 12.5684 20.5684Z M20.5684 12.5684C19.6642 13.4726 19.2121 13.9247 18.6601 13.9892C18.5368 14.0036 18.4123 14.0036 18.2891 13.9892C17.737 13.9247 17.2849 13.4726 16.3807 12.5684L11.4316 7.6193C10.5274 6.71511 10.0753 6.26301 10.0108 5.71092C9.9964 5.58768 9.9964 5.46318 10.0108 5.33994C10.0753 4.78785 10.5274 4.33575 11.4316 3.43156C12.3358 2.52737 12.7879 2.07528 13.3399 2.0108C13.4632 1.9964 13.5877 1.9964 13.7109 2.0108C14.263 2.07528 14.7151 2.52737 15.6193 3.43156L20.5684 8.3807C21.4726 9.28489 21.9247 9.73699 21.9892 10.2891C22.0036 10.4123 22.0036 10.5368 21.9892 10.6601C21.9247 11.2121 21.4726 11.6642 20.5684 12.5684Z M18.0195 2.49829L21.1235 5.6023 M2.49805 18.0182L5.60206 21.1222"),
        new("code_square", "Código", "M15.5 9L15.6716 9.17157C17.0049 10.5049 17.6716 11.1716 17.6716 12C17.6716 12.8284 17.0049 13.4951 15.6716 14.8284L15.5 15 M13.2939 7.17038L11.9998 12L10.7058 16.8296 M8.4997 9L8.32813 9.17157C6.99479 10.5049 6.32812 11.1716 6.32812 12C6.32812 12.8284 6.99479 13.4951 8.32813 14.8284L8.4997 15 M12 22C7.28595 22 4.92893 22 3.46447 20.5355C2 19.0711 2 16.714 2 12C2 7.28595 2 4.92893 3.46447 3.46447C4.92893 2 7.28595 2 12 2C16.714 2 19.0711 2 20.5355 3.46447C22 4.92893 22 7.28595 22 12C22 16.714 22 19.0711 20.5355 20.5355C19.0711 22 16.714 22 12 22Z"),
        new("book_bookmark", "Estudio", "M10 22H14C16.8284 22 18.2426 22 19.1213 21.1213C20 20.2426 20 18.8284 20 16V8C20 5.17157 20 3.75736 19.1213 2.87868C18.2426 2 16.8284 2 14 2H10C7.17157 2 5.75736 2 4.87868 2.87868C4 3.75736 4 5.17157 4 8V16C4 18.8284 4 20.2426 4.87868 21.1213C5.75736 22 7.17157 22 10 22Z M7 16V2.5 M13 16V19.5309C13 19.8065 13 19.9443 12.9051 20C12.8103 20.0557 12.6806 19.9941 12.4211 19.8708L11.1789 19.2808C11.0911 19.2391 11.0472 19.2182 11 19.2182C10.9528 19.2182 10.9089 19.2391 10.8211 19.2808L9.57889 19.8708C9.31943 19.9941 9.18971 20.0557 9.09485 20C9 19.9443 9 19.8065 9 19.5309V16.45 M19.9995 16H7.89761C6.96764 16 6.50265 16 6.12115 16.1022C5.08587 16.3796 4.29889 17.109 4.02148 18.1443"),
        new("flame", "Racha", "M15.3588 21.751C17.3819 21.1214 20 19.2545 20 15C20 10.3781 14.9439 5.41388 11.5727 2.84582C11.0161 2.42178 10.2157 2.72711 9.95605 3.37691C8.31029 7.49481 4 11.8535 4 15C4 18.1069 6.24558 20.3088 8.08142 21.3715C8.50204 21.615 8.91147 21.107 8.69077 20.674C8.20479 19.7206 7.73333 18.4892 7.73333 17.5C7.73333 16.1286 8.77825 15.0265 9.52461 14.3198C9.71604 14.1385 10.016 14.1414 10.182 14.3462C10.4901 14.7265 10.7982 15.2078 11.1063 15.5975C11.2872 15.8262 11.6241 15.8059 11.7828 15.5613C12.7689 14.0418 12.9976 12.1029 13.0507 10.6537C13.0667 10.2162 13.5786 10.0014 13.8721 10.3261C15.1559 11.7465 16.8 14.0494 16.8 16C16.8 17.8159 15.7823 19.7462 14.9019 21.0114C14.6438 21.3823 14.9274 21.8852 15.3588 21.751Z"),
        new("cup_star", "Meta", "M5.03907 5.70647C5.21983 10.2595 6.24021 16 12.0002 16C17.7601 16 18.7805 10.2595 18.9612 5.70647C19.0115 4.43998 19.0367 3.80673 18.5609 3.22083C18.0852 2.63494 17.5159 2.53887 16.3771 2.34674C15.2531 2.15709 13.7837 2 12.0002 2C10.2166 2 8.74724 2.15709 7.62318 2.34674C6.48445 2.53887 5.91508 2.63494 5.43937 3.22083C4.96365 3.80673 4.98879 4.43998 5.03907 5.70647Z M12 16V19 M8.5 22H15.5L15.1608 20.3039C15.0673 19.8365 14.6569 19.5 14.1802 19.5H9.8198C9.34312 19.5 8.93271 19.8365 8.83922 20.3039L8.5 22Z M10.4028 6.68841L10.2119 6.73161C9.47396 6.89857 9.10501 6.98205 9.01723 7.26432C8.92945 7.54659 9.18097 7.84072 9.68403 8.42898L9.81418 8.58117C9.95713 8.74833 10.0286 8.83191 10.0608 8.93531C10.0929 9.03872 10.0821 9.15023 10.0605 9.37327L10.0408 9.57632C9.96476 10.3612 9.92674 10.7536 10.1565 10.9281C10.3864 11.1025 10.7318 10.9435 11.4227 10.6254L11.6014 10.5431C11.7978 10.4527 11.8959 10.4075 12 10.4075C12.1041 10.4075 12.2022 10.4527 12.3986 10.5431L12.5773 10.6254C13.2682 10.9435 13.6136 11.1025 13.8435 10.9281C14.0733 10.7536 14.0352 10.3612 13.9592 9.57632L13.9395 9.37327C13.9179 9.15023 13.9071 9.03872 13.9392 8.93531C13.9714 8.83191 14.0429 8.74833 14.1858 8.58117L14.316 8.42898C14.819 7.84072 15.0706 7.54659 14.9828 7.26432C14.895 6.98205 14.526 6.89857 13.7881 6.73161L13.5972 6.68841C13.3875 6.64097 13.2827 6.61725 13.1985 6.55334C13.1143 6.48944 13.0603 6.39258 12.9524 6.19887L12.8541 6.02251C12.4741 5.34084 12.2841 5 12 5C11.7159 5 11.5259 5.34084 11.1459 6.02251L11.0476 6.19887C10.9397 6.39258 10.8857 6.48944 10.8015 6.55334C10.7173 6.61725 10.6125 6.64097 10.4028 6.68841Z M6 22H18 M17.6401 12.422L20.4567 10.8572C21.2091 10.4392 21.5853 10.2302 21.7925 9.87809C21.9997 9.52598 21.9997 9.09561 21.9997 8.23487L21.9997 8.16234C21.9998 7.11873 21.9998 6.59692 21.7166 6.20408C21.4335 5.81124 20.9385 5.64623 19.9484 5.31621L18.9998 5 M6.36008 12.4223L3.54305 10.8572C2.79063 10.4392 2.41442 10.2302 2.20723 9.87809C2.00004 9.52598 2.00003 9.09561 2 8.23487L2 8.16234C1.99997 7.11873 1.99996 6.59692 2.2831 6.20408C2.56623 5.81124 3.06126 5.64623 4.05132 5.31621L4.99994 5"),
        new("music_note", "Música", "M13 18V10V2 M9 22C11.2091 22 13 20.2091 13 18C13 15.7909 11.2091 14 9 14C6.79086 14 5 15.7909 5 18C5 20.2091 6.79086 22 9 22Z M19 8C15.6863 8 13 5.31371 13 2"),
        new("heart_pulse", "Salud", "M21 12H18.6361C17.9781 12 17.6491 12 17.3578 12.1298C17.0665 12.2595 16.8463 12.5042 16.4059 12.9934L15.3767 14.137C15.0154 14.5384 14.8348 14.7391 14.6057 14.7342C14.3766 14.7293 14.2049 14.5212 13.8616 14.105L10.3334 9.82838C10.0133 9.44035 9.85321 9.24634 9.63599 9.23329C9.41877 9.22024 9.23663 9.3937 8.87237 9.74062L7.36895 11.1724C6.93985 11.5811 6.72529 11.7855 6.45709 11.8927C6.18887 12 5.89258 12 5.3 12H3 M2 9.26044C2 13.0079 6.01943 16.9714 8.96173 19.3707C10.2937 20.4569 10.9597 21 12 21C13.0403 21 13.7063 20.4569 15.0383 19.3707C17.9806 16.9714 22 13.008 22 9.2604C22 3.34931 16.4998 0.662637 12 5.49877C7.50016 0.662637 2 3.3495 2 9.26044Z"),
        new("bolt", "Energía", "M8.73167 5.77133L5.66953 9.91436C4.3848 11.6526 3.74244 12.5217 4.09639 13.205C4.10225 13.2164 4.10829 13.2276 4.1145 13.2387C4.48945 13.9117 5.59888 13.9117 7.81775 13.9117C9.05079 13.9117 9.6673 13.9117 10.054 14.2754L10.074 14.2946C10.4526 14.6662 10.4526 15.2585 10.4526 16.4433L10.4525 16.7528C10.4525 20.0375 10.4525 21.6798 11.3758 21.9628C12.2992 22.2458 13.2889 20.9067 15.2683 18.2287L18.3304 14.0857C19.6152 12.3475 20.2576 11.4784 19.9036 10.795C19.8977 10.7837 19.8917 10.7724 19.8855 10.7613C19.5106 10.0884 18.4011 10.0884 16.1822 10.0884C14.9492 10.0884 14.3327 10.0884 13.946 9.72466L13.926 9.70541C13.5474 9.33386 13.5474 8.74151 13.5474 7.55682V7.24712C13.5474 3.96249 13.5474 2.32018 12.6241 2.03721C11.7007 1.75425 10.711 3.09327 8.73167 5.77133Z"),
        new("wallet", "Finanzas", "M6 8H10 M18.2308 9H20.8333C20.9167 9 20.9583 9 20.9935 9.00214C21.5328 9.03496 21.9623 9.43384 21.9977 9.9346C22 9.96726 22 10.006 22 10.0833V13.9167C22 13.994 22 14.0327 21.9977 14.0654C21.9623 14.5662 21.5328 14.965 20.9935 14.9979C20.9583 15 20.9167 15 20.8333 15H18.2308C16.4465 15 15 13.6569 15 12C15 10.3431 16.4465 9 18.2308 9Z M20.965 9C20.8873 7.1277 20.6366 5.97975 19.8284 5.17157C18.6569 4 16.7712 4 13 4H10C6.22876 4 4.34315 4 3.17157 5.17157C2 6.34315 2 8.22876 2 12C2 15.7712 2 17.6569 3.17157 18.8284C4.34315 20 6.22876 20 10 20H13C16.7712 20 18.6569 20 19.8284 18.8284C20.6366 18.0203 20.8873 16.8723 20.965 15 M17.9912 12H18.0002"),
        new("laptop", "Trabajo", "M7 18H17C18.8856 18 19.8284 18 20.4142 17.4142C21 16.8284 21 15.8856 21 14V9C21 6.17157 21 4.75736 20.1213 3.87868C19.2426 3 17.8284 3 15 3H9C6.17157 3 4.75736 3 3.87868 3.87868C3 4.75736 3 6.17157 3 9V14C3 15.8856 3 16.8284 3.58579 17.4142C4.17157 18 5.11438 18 7 18Z M22 21H2 M15 15H9"),
        new("moon", "Descanso", "M12 22C17.5228 22 22 17.5228 22 12C22 11.5373 21.3065 11.4608 21.0672 11.8568C19.9289 13.7406 17.8615 15 15.5 15C11.9101 15 9 12.0899 9 8.5C9 6.13845 10.2594 4.07105 12.1432 2.93276C12.5392 2.69347 12.4627 2 12 2C6.47715 2 2 6.47715 2 12C2 17.5228 6.47715 22 12 22Z")
    ];

    public static string ResolveIconKey(CategoryItem cat)
    {
        if (!string.IsNullOrWhiteSpace(cat.Icon))
        {
            string trimmed = cat.Icon.Trim();
            if (Options.Any(o => o.Key == trimmed))
                return trimmed;
        }

        return cat.Id switch
        {
            "cat_fisica" => "dumbbell",
            "cat_pc" => "code_square",
            "cat_estudio" => "book_bookmark",
            _ => "widget"
        };
    }

    public static string GetPath(string iconKey)
        => Options.FirstOrDefault(o => o.Key == iconKey)?.PathData ?? Options[0].PathData;
}

public sealed class GridCellViewModel : ObservableObject
{
    private static readonly SolidColorBrush SelectedBorderBrush = new(Color.FromArgb(255, 184, 245, 0));
    private static readonly SolidColorBrush TodayBorderBrush = new(Color.FromArgb(145, 184, 245, 0));
    private static readonly SolidColorBrush FutureBorderBrush = new(Color.FromArgb(0, 0, 0, 0));
    private static readonly SolidColorBrush PastBorderBrush = new(Color.FromArgb(18, 255, 255, 255));

    private static readonly SolidColorBrush FutureLetterBrush = new(Color.FromArgb(72, 148, 153, 166));
    private static readonly SolidColorBrush DarkLetterBrush = new(Color.FromArgb(235, 13, 14, 18));
    private static readonly SolidColorBrush BrightLetterBrush = new(Color.FromArgb(235, 242, 244, 247));
    private static readonly SolidColorBrush MutedLetterBrush = new(Color.FromArgb(165, 148, 153, 166));

    private static readonly SolidColorBrush FutureFillBrush = new(Color.FromArgb(105, 30, 33, 41));
    private static readonly SolidColorBrush EmptyPastFillBrush = new(Color.FromArgb(255, 44, 48, 61));
    private static readonly SolidColorBrush Level1FillBrush = new(Color.FromArgb(90, 184, 245, 0));
    private static readonly SolidColorBrush Level2FillBrush = new(Color.FromArgb(148, 184, 245, 0));
    private static readonly SolidColorBrush Level3FillBrush = new(Color.FromArgb(204, 184, 245, 0));
    private static readonly SolidColorBrush Level4FillBrush = new(Color.FromArgb(255, 184, 245, 0));

    private int _completedCount;
    private bool _isSelected;
    private double _weekOpacity = 1.0;

    public DateOnly Date { get; init; }
    public string DateFormatted => Date.ToString("dddd dd MMM");
    public bool IsFuture { get; init; }
    public bool IsToday { get; init; }
    public bool IsEditable { get; init; }
    public bool IsCurrentWeek { get; init; }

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

    public double CellOpacity => IsSelected ? Math.Max(WeekOpacity, 0.92) : WeekOpacity;

    /// <summary>
    /// Mostrar la inicial del día (L, M, X, J, V, S, D) únicamente en las casillas de la semana actual.
    /// </summary>
    public string DayLetter => !IsCurrentWeek
        ? string.Empty
        : Date.DayOfWeek switch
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
        ? SelectedBorderBrush
        : IsToday
            ? TodayBorderBrush
            : IsFuture
                ? FutureBorderBrush
                : PastBorderBrush;

    public SolidColorBrush DayLetterForeground
    {
        get
        {
            if (IsFuture) return FutureLetterBrush;
            if (CompletedCount >= 2) return DarkLetterBrush;
            if (CompletedCount == 1) return BrightLetterBrush;
            return MutedLetterBrush;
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
        if (isFuture) return FutureFillBrush;

        return count switch
        {
            <= 0 => EmptyPastFillBrush,
            1 => Level1FillBrush,
            2 => Level2FillBrush,
            3 => Level3FillBrush,
            _ => Level4FillBrush
        };
    }
}

public sealed class GridWeekColumnViewModel
{
    public int WeekIndex { get; init; }
    public ObservableCollection<GridCellViewModel> Days { get; } = [];
}

public sealed class SidebarCategoryItemViewModel : ObservableObject
{
    private bool _isSelected;

    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string SolarIconPath { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(BackgroundBrush));
                OnPropertyChanged(nameof(ForegroundBrush));
            }
        }
    }

    public SolidColorBrush BackgroundBrush => IsSelected
        ? new SolidColorBrush(Color.FromArgb(38, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

    public SolidColorBrush ForegroundBrush => IsSelected
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 148, 153, 166));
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
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 18, 19, 24));

    public SolidColorBrush CheckIndicatorBorder => IsCompletedOnSelectedDate
        ? new SolidColorBrush(Color.FromArgb(0, 0, 0, 0))
        : new SolidColorBrush(Color.FromArgb(255, 52, 56, 68));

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
    public string SolarIconPath => SolarCategoryIcons.GetPath(SolarCategoryIcons.ResolveIconKey(Model));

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

    private const int DesktopGridWeeks = 40;

    public ObservableCollection<GridWeekColumnViewModel> GridColumns { get; } = [];
    public ObservableCollection<CategoryGroupViewModel> ActiveCategoryGroups { get; } = [];
    public ObservableCollection<SidebarCategoryItemViewModel> SidebarCategories { get; } = [];
    public ObservableCollection<ActivityItem> ArchivedActivities { get; } = [];
    public ObservableCollection<string> SelectedDayReadOnlySummary { get; } = [];

    public event Action? BentoLayoutInvalidated;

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

    public SolidColorBrush SyncDotBrush => IsCloudOnline
        ? new SolidColorBrush(Color.FromArgb(255, 184, 245, 0))
        : new SolidColorBrush(Color.FromArgb(255, 239, 68, 68));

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

        _firestoreWatcher.RemoteSnapshotUpdated += (remoteSnapshot, epochAtStart) =>
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                // Barrera en UI Thread: rechazar snapshots obsoletos si el usuario tocó una casilla en vuelo
                if (_firestoreWatcher.CurrentMutationEpoch != epochAtStart || _firestoreWatcher.HasPendingToggles)
                {
                    return;
                }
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

    public bool IsCategoryInSidebar(string categoryId)
    {
        if (_deviceSettings.SidebarCategoryIds is null)
        {
            return true;
        }
        return _deviceSettings.SidebarCategoryIds.Contains(categoryId);
    }

    public async Task UpdateSidebarCategoryIdsAsync(IEnumerable<string> enabledCategoryIds)
    {
        _deviceSettings.SidebarCategoryIds = enabledCategoryIds.Distinct().ToList();
        RebuildSidebarCategories();
        await _cacheStore.SaveDeviceSettingsAsync(_deviceSettings);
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

    public async Task OnWindowActivatedAsync()
        => await _firestoreWatcher.OnWindowActivatedSyncAsync();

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

    public async Task UpdateCategoryIconAsync(string categoryId, string iconKey)
    {
        CategoryItem? cat = _snapshot.Categories.FirstOrDefault(c => c.Id == categoryId);
        if (cat is null || cat.Icon == iconKey) return;

        cat.Icon = iconKey;
        RebuildAllViewModels();

        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertCategory,
            CategoryPayload = cat
        });
    }

    public async Task CreateCategoryAsync(string categoryName, string iconKey = "widget")
    {
        if (string.IsNullOrWhiteSpace(categoryName)) return;

        int nextOrder = _snapshot.Categories.Select(c => c.Order).DefaultIfEmpty(0).Max() + 1;
        var category = new CategoryItem
        {
            Id = $"cat_{Guid.NewGuid():N}"[..14],
            Name = categoryName.Trim(),
            Icon = iconKey,
            Order = nextOrder,
            IsArchived = false,
            CreatedAt = DateTime.UtcNow.ToString("O")
        };

        _snapshot.Categories.Add(category);

        if (_deviceSettings.SidebarCategoryIds is not null && !_deviceSettings.SidebarCategoryIds.Contains(category.Id))
        {
            _deviceSettings.SidebarCategoryIds.Add(category.Id);
            await _cacheStore.SaveDeviceSettingsAsync(_deviceSettings);
        }

        RebuildAllViewModels();

        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertCategory,
            CategoryPayload = category
        });
    }

    private void RebuildGridColumns()
    {
        int rollover = _snapshot.Config.DayRolloverHour;
        DateOnly logicalToday = LogicalDateService.GetLogicalToday(rollover);
        DateOnly currentMonday = LogicalDateService.GetStartOfWeekMonday(logicalToday);
        DateOnly currentSunday = currentMonday.AddDays(6);

        DateOnly firstUse = LogicalDateService.ParseDateOrToday(_snapshot.Config.FirstUseDate, rollover);
        IReadOnlyList<DateOnly> gridDates = LogicalDateService.GetProgressiveGridDates(firstUse, logicalToday, DesktopGridWeeks);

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
            bool isCurrentWeek = date >= currentMonday && date <= currentSunday;
            currentColumn.Days.Add(new GridCellViewModel
            {
                Date = date,
                IsFuture = date > logicalToday,
                IsToday = date == logicalToday,
                IsEditable = LogicalDateService.IsEditable(date, rollover),
                IsCurrentWeek = isCurrentWeek,
                CompletedCount = count,
                IsSelected = date == SelectedDate
            });
        }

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
    }

    private void RebuildSidebarCategories()
    {
        SidebarCategories.Clear();
        foreach (CategoryItem cat in _snapshot.Categories.Where(c => !c.IsArchived).OrderBy(c => c.Order))
        {
            if (!IsCategoryInSidebar(cat.Id))
            {
                continue;
            }

            SidebarCategories.Add(new SidebarCategoryItemViewModel
            {
                Id = cat.Id,
                Name = cat.Name,
                SolarIconPath = SolarCategoryIcons.GetPath(SolarCategoryIcons.ResolveIconKey(cat)),
                IsSelected = ActiveCategoryFilterId == cat.Id
            });
        }
    }

    private void RebuildAllViewModels()
    {
        int rollover = _snapshot.Config.DayRolloverHour;
        IsSelectedDateEditable = LogicalDateService.IsEditable(SelectedDate, rollover);
        NotifyDaySelectorBrushes();
        NotifyRailBrushes();

        RebuildGridColumns();
        RebuildSidebarCategories();

        HashSet<string> completedOnSelected = GetCompletedActivityIdsForDate(SelectedDate);

        ActiveCategoryGroups.Clear();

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

            ActiveCategoryGroups.Add(groupVm);
        }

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
        foreach (SidebarCategoryItemViewModel item in SidebarCategories)
        {
            item.IsSelected = ActiveCategoryFilterId == item.Id;
        }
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
