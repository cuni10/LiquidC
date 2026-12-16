using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using LiquidC.Windows.Controls;
using LiquidC.Windows.Core.Models;
using LiquidC.Windows.Core.Services;
using LiquidC.Windows.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Storage.Pickers;
using Windows.System;
using WinRT.Interop;

namespace LiquidC.Windows;

public sealed partial class MainWindow : Window
{
    private const int WM_ERASEBKGND = 0x0014;
    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint WM_SETICON = 0x0080;
    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x0010;
    private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
    private const int DWMWA_CLOAK = 13;
    private const int DWMWA_CLOAKED = 14;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const nuint MinSizeSubclassId = 101;
    private const double MinWindowDipWidth = 920.0;
    private const double MinWindowDipHeight = 600.0;
    private const double DefaultWindowDipWidth = 1240.0;
    private const double DefaultWindowDipHeight = 780.0;

    private readonly Stopwatch _startupSw = Stopwatch.StartNew();
    private IntPtr _hWnd;
    private IntPtr _hSmallIcon;
    private IntPtr _hBigIcon;
    private IntPtr _hDarkBrush;
    private SubclassProc? _subclassDelegate;
    private bool _liquidGlassInitialized;
    private bool _startupRevealStarted;
    private bool _isWindowUncloaked;
    private bool _isLoggingIn;
    private readonly TaskCompletionSource _windowUncloakedTcs = new();
    private readonly TaskCompletionSource _startupAppearanceReadyTcs = new();
    private readonly TaskCompletionSource _splashIconReadyTcs = new();
    private readonly TaskCompletionSource _wallpaperReadyTcs = new();
    private string? _loadedWallpaperPath;
    private TaskCompletionSource<bool>? _activeModalTcs;

    private readonly Dictionary<string, FrameworkElement> _categoryCardPool = [];
    private int _currentCategoryColumns = -1;
    private bool _wasInspectorOpen;

    public DashboardViewModel ViewModel { get; }

    public MainWindow()
    {
        this.InitializeComponent();

        ViewModel = new DashboardViewModel(DispatcherQueue);
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.GridCellsUpdated += OnGridCellsUpdated;
        ViewModel.CategoryPanelsUpdated += OnCategoryPanelsUpdated;
        ViewModel.StatsUpdated += RenderWindowsStatsView;
        ViewModel.CategoryFilterChanged += OnCategoryFilterChanged;

        ActivityMatrix.CellTapped += OnActivityMatrixCellTappedAsync;
        RootGrid.Loaded += (_, _) => ConfigureLiquidGlassEffects();

        ConfigureWindowAndBackdrop();
        _ = InitializeViewModelAndWallpaperAsync();
    }

    private void ConfigureWindowAndBackdrop()
    {
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBarDragRegion);

        _hWnd = WindowNative.GetWindowHandle(this);
        PrepareDarkDwmAndCloak(_hWnd);
        InstallMinMaxWindowSubclass(_hWnd);
        ApplyInitialDpiAwareWindowSize(_hWnd);
        ApplyWindowIcons(_hWnd);
        _ = EnsureUncloakedFailsafeAsync();

        this.Activated += async (_, args) =>
        {
            bool active = args.WindowActivationState != WindowActivationState.Deactivated;
            ViewModel.SetWindowActive(active);
            if (active && ViewModel.IsLoggedIn)
            {
                await ViewModel.OnWindowActivatedAsync();
            }
        };
        this.Closed += (_, _) =>
        {
            DetachMinMaxWindowSubclass();
            ReleaseWindowIcons();
            if (_hDarkBrush != IntPtr.Zero)
            {
                DeleteObject(_hDarkBrush);
                _hDarkBrush = IntPtr.Zero;
            }
        };
    }

    private void ApplyWindowIcons(IntPtr hWnd)
    {
        try
        {
            string iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(iconPath))
            {
                WindowId windowId = Win32Interop.GetWindowIdFromWindow(hWnd);
                AppWindow appWindow = AppWindow.GetFromWindowId(windowId);
                appWindow.Title = "LiquidC";
                appWindow.SetIcon(iconPath);

                ReleaseWindowIcons();
                _hSmallIcon = LoadImageW(IntPtr.Zero, iconPath, IMAGE_ICON, 16, 16, LR_LOADFROMFILE);
                _hBigIcon = LoadImageW(IntPtr.Zero, iconPath, IMAGE_ICON, 48, 48, LR_LOADFROMFILE);

                if (_hSmallIcon != IntPtr.Zero)
                {
                    SendMessageW(hWnd, WM_SETICON, (IntPtr)0, _hSmallIcon);
                }
                if (_hBigIcon != IntPtr.Zero)
                {
                    SendMessageW(hWnd, WM_SETICON, (IntPtr)1, _hBigIcon);
                }
            }

            string splashLogoPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app_logo_windows.png");
            if (File.Exists(splashLogoPath))
            {
                var splashBmp = new BitmapImage
                {
                    DecodePixelType = DecodePixelType.Logical,
                    DecodePixelWidth = 176,
                    UriSource = new Uri(splashLogoPath)
                };
                splashBmp.ImageOpened += (_, _) => _splashIconReadyTcs.TrySetResult();
                splashBmp.ImageFailed += (_, _) => _splashIconReadyTcs.TrySetResult();
                StartupIconImage.Source = splashBmp;
                LoginLogoImage.Source = splashBmp;
            }
            else
            {
                _splashIconReadyTcs.TrySetResult();
            }
        }
        catch
        {
            _splashIconReadyTcs.TrySetResult();
        }
    }

    private void ReleaseWindowIcons()
    {
        if (_hSmallIcon != IntPtr.Zero)
        {
            DestroyIcon(_hSmallIcon);
            _hSmallIcon = IntPtr.Zero;
        }
        if (_hBigIcon != IntPtr.Zero)
        {
            DestroyIcon(_hBigIcon);
            _hBigIcon = IntPtr.Zero;
        }
    }

    private void ConfigureLiquidGlassEffects()
    {
        if (_liquidGlassInitialized) return;
        _liquidGlassInitialized = true;

        LiquidGlassSurface.AttachProgressiveScrollEdge(TopEdgeBlurHost, fromTop: true);
        LiquidGlassSurface.AttachProgressiveScrollEdge(BottomEdgeBlurHost, fromTop: false);
        LiquidGlassSurface.AttachCapsuleGlass(TopPillGlassHost, cornerRadius: 20.0f);
        LiquidGlassSurface.AttachCircleNeonGlass(TopPlusGlassHost);
        LiquidGlassSurface.AttachLeftRailGlass(LeftRailGlassHost, cornerRadius: 26.0f);
        LiquidGlassSurface.AttachInspectorGlass(InspectorGlassHost, cornerRadius: 22.0f);
        ElementCompositionPreview.SetIsTranslationEnabled(InspectorRootGrid, true);
        LiquidGlassSurface.AttachRoundedClip(InspectorScrollClipHost, cornerRadius: 22.0f);
        LiquidGlassSurface.AttachCircleNeonGlass(InspectorEditGlassHost, diagName: "InspectorEditCircle", coreBlur: 6.0f, coreLift: 0.025f);
        LiquidGlassSurface.AttachCircleNeonGlass(InspectorCloseGlassHost, diagName: "InspectorCloseCircle", coreBlur: 6.0f, coreLift: 0.025f);
        LiquidGlassSurface.AttachModalScrollEdge(InspectorTopEdgeBlurHost, fromTop: true);
        LiquidGlassSurface.AttachModalScrollEdge(InspectorBottomEdgeBlurHost, fromTop: false);
        LiquidGlassSurface.AttachStartupLoadingGlass(StartupGlassHost);
        LiquidGlassSurface.AttachModalGlass(LiquidModalGlassHost, cornerRadius: 24.0f);
        LiquidGlassSurface.AttachRoundedClip(ModalScrollClipHost, cornerRadius: 24.0f);
        LiquidGlassSurface.AttachCircleNeonGlass(ModalCloseGlassHost, diagName: "ModalCloseCircle", coreBlur: 6.0f, coreLift: 0.025f);
        LiquidGlassSurface.AttachModalScrollEdge(ModalTopEdgeBlurHost, fromTop: true);
        LiquidGlassSurface.AttachModalGlass(LoginCardGlassHost, cornerRadius: 24.0f);
        LiquidGlassSurface.AttachModalActionPillGlass(LoginConnectGlassHost, cornerRadius: 12.0f);
        LiquidGlassSurface.FlushDiagnosticLog();

        StartStartupPulseAnimation();
        _ = UncloakAfterFirstFrameAsync();

        if (!ViewModel.IsInitializing && !_startupRevealStarted)
        {
            _ = RevealFromStartupGlassAsync();
        }
    }

    private void PrepareDarkDwmAndCloak(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return;
        try
        {
            _hDarkBrush = CreateSolidBrush(0x00120E0D);

            int darkMode = 1;
            _ = DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

            // COLORREF 0x00BBGGRR matching #FF0D0E12 so DWM never paints a light frame before XAML loads.
            int captionColor = 0x00120E0D;
            _ = DwmSetWindowAttribute(hWnd, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));

            int disableTransitions = 1;
            _ = DwmSetWindowAttribute(hWnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref disableTransitions, sizeof(int));

            int cloak = 1;
            int hrCloak = DwmSetWindowAttribute(hWnd, DWMWA_CLOAK, ref cloak, sizeof(int));
            LiquidGlassSurface.RecordDiag($"StartupCloak(t={_startupSw.ElapsedMilliseconds}ms): hr=0x{hrCloak:X}");
        }
        catch
        {
            _windowUncloakedTcs.TrySetResult();
        }
    }

    private async Task UncloakAfterFirstFrameAsync()
    {
        try
        {
            LiquidGlassSurface.RecordDiag($"Loaded(t={_startupSw.ElapsedMilliseconds}ms)");
            RootGrid.UpdateLayout();

            // Espera ajustes locales de fondo + decodificación de ícono y wallpaper antes de desocultar.
            await Task.WhenAny(
                Task.WhenAll(_startupAppearanceReadyTcs.Task, _splashIconReadyTcs.Task, _wallpaperReadyTcs.Task),
                Task.Delay(450));

            // Espera 3 cuadros del compositor XAML para garantizar contenido + Liquid Glass renderizados.
            await WaitForRenderFramesAsync(3, timeoutMs: 350);
            await Task.Delay(40);
        }
        catch
        {
        }
        finally
        {
            UncloakWindow();
        }
    }

    private async Task WaitForRenderFramesAsync(int targetFrames, int timeoutMs)
    {
        int count = 0;
        var tcs = new TaskCompletionSource();
        long startMs = _startupSw.ElapsedMilliseconds;

        void OnRendering(object? sender, object e)
        {
            count++;
            if (count >= targetFrames)
            {
                tcs.TrySetResult();
            }
        }

        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
        try
        {
            await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
        }
        finally
        {
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
            LiquidGlassSurface.RecordDiag($"RenderFrames(count={count},dt={_startupSw.ElapsedMilliseconds - startMs}ms)");
        }
    }

    private async Task EnsureUncloakedFailsafeAsync()
    {
        await Task.Delay(1100);
        UncloakWindow();
    }

    private void UncloakWindow()
    {
        if (_isWindowUncloaked) return;
        _isWindowUncloaked = true;

        try
        {
            if (_hWnd != IntPtr.Zero)
            {
                int preCloaked = -1;
                _ = DwmGetWindowAttribute(_hWnd, DWMWA_CLOAKED, out preCloaked, sizeof(int));

                int cloak = 0;
                int hrUncloak = DwmSetWindowAttribute(_hWnd, DWMWA_CLOAK, ref cloak, sizeof(int));
                int postCloaked = -1;
                _ = DwmGetWindowAttribute(_hWnd, DWMWA_CLOAKED, out postCloaked, sizeof(int));
                bool visible = IsWindowVisible(_hWnd);
                LiquidGlassSurface.RecordDiag($"StartupUncloak(t={_startupSw.ElapsedMilliseconds}ms): hr=0x{hrUncloak:X} pre={preCloaked} post={postCloaked} vis={visible}");
                LiquidGlassSurface.FlushDiagnosticLog();

                _ = RestoreDwmTransitionsLaterAsync(_hWnd);
            }
        }
        catch
        {
        }
        finally
        {
            _windowUncloakedTcs.TrySetResult();
        }
    }

    private static async Task RestoreDwmTransitionsLaterAsync(IntPtr hWnd)
    {
        await Task.Delay(250);
        try
        {
            int disableTransitions = 0;
            _ = DwmSetWindowAttribute(hWnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref disableTransitions, sizeof(int));
        }
        catch
        {
        }
    }

    private void StartStartupPulseAnimation()
    {
        try
        {
            Visual iconVisual = ElementCompositionPreview.GetElementVisual(StartupIconHost);
            Compositor compositor = iconVisual.Compositor;
            iconVisual.CenterPoint = new Vector3(42.0f, 42.0f, 0.0f);

            var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.45f, 0.05f), new Vector2(0.55f, 0.95f));
            var opacityAnim = compositor.CreateScalarKeyFrameAnimation();
            opacityAnim.InsertKeyFrame(0.0f, 0.82f, ease);
            opacityAnim.InsertKeyFrame(0.5f, 1.00f, ease);
            opacityAnim.InsertKeyFrame(1.0f, 0.82f, ease);
            opacityAnim.Duration = TimeSpan.FromMilliseconds(1250);
            opacityAnim.IterationBehavior = AnimationIterationBehavior.Forever;

            var scaleAnim = compositor.CreateVector3KeyFrameAnimation();
            scaleAnim.InsertKeyFrame(0.0f, new Vector3(0.95f, 0.95f, 1.0f), ease);
            scaleAnim.InsertKeyFrame(0.5f, new Vector3(1.04f, 1.04f, 1.0f), ease);
            scaleAnim.InsertKeyFrame(1.0f, new Vector3(0.95f, 0.95f, 1.0f), ease);
            scaleAnim.Duration = TimeSpan.FromMilliseconds(1250);
            scaleAnim.IterationBehavior = AnimationIterationBehavior.Forever;

            iconVisual.StartAnimation("Opacity", opacityAnim);
            iconVisual.StartAnimation("Scale", scaleAnim);
        }
        catch
        {
        }
    }

    private void StopStartupPulseAnimation()
    {
        try
        {
            Visual iconVisual = ElementCompositionPreview.GetElementVisual(StartupIconHost);
            iconVisual.StopAnimation("Opacity");
            iconVisual.StopAnimation("Scale");
        }
        catch
        {
        }
    }

    private async void OnActivityMatrixCellTappedAsync(GridCellViewModel cell)
    {
        if (cell.IsFuture) return;

        ViewModel.SelectGridDate(cell.Date);

        if (!cell.IsEditable)
        {
            var panel = new StackPanel { Spacing = 8 };
            if (ViewModel.SelectedDayReadOnlySummary.Count == 0)
            {
                panel.Children.Add(CreateModalSectionCard(new TextBlock
                {
                    Text = "Sin actividades completadas en esta fecha.",
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
                }));
            }
            else
            {
                foreach (string entry in ViewModel.SelectedDayReadOnlySummary)
                {
                    var row = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 10,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    row.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
                    {
                        Width = 7,
                        Height = 7,
                        Fill = new SolidColorBrush(ColorHelper.FromArgb(255, 184, 245, 0)),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    row.Children.Add(new TextBlock
                    {
                        Text = entry,
                        FontSize = 13,
                        Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 242, 244, 247)),
                        TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    panel.Children.Add(CreateModalSectionCard(row));
                }
            }

            await ShowLiquidModalAsync(
                title: cell.Date.ToString("dd MMM yyyy"),
                iconElement: CreatePreScaledIconElement(
                    SolarSystemIcons.Calendar14,
                    ColorHelper.FromArgb(255, 184, 245, 0),
                    14,
                    1.65),
                body: panel,
                buildFooter: footer =>
                {
                    footer.Children.Add(CreateFloatingGlassPillButton(
                        "Cerrar",
                        isPrimary: false,
                        onClick: () => CloseLiquidModal(accepted: false)));
                });
        }
    }

    private void OnGridCellsUpdated() => ActivityMatrix.UpdateCells(ViewModel.GridCells);

    private void OnCategoryPanelsUpdated() => SyncCategoryCards();

    private void OnCategoryFilterChanged() => RelayoutCategoryCards(animateFilterTransition: true);

    private void SyncCategoryCards()
    {
        var template = (DataTemplate)RootGrid.Resources["CategoryCardTemplate"];
        var activeIds = ViewModel.AllActiveCategoryGroups.Select(g => g.Id).ToHashSet();

        foreach (string staleId in _categoryCardPool.Keys.Where(id => !activeIds.Contains(id)).ToList())
        {
            if (_categoryCardPool.Remove(staleId, out FrameworkElement? staleCard))
            {
                CategoriesHostGrid.Children.Remove(staleCard);
            }
        }

        foreach (CategoryGroupViewModel groupVm in ViewModel.AllActiveCategoryGroups)
        {
            if (!_categoryCardPool.TryGetValue(groupVm.Id, out FrameworkElement? card))
            {
                card = (FrameworkElement)template.LoadContent();
                ElementCompositionPreview.SetIsTranslationEnabled(card, true);
                _categoryCardPool[groupVm.Id] = card;
                CategoriesHostGrid.Children.Add(card);
            }
            card.DataContext = groupVm;
        }

        RelayoutCategoryCards(animateFilterTransition: false);
    }

    private void OnCategoriesHostSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool single = ViewModel.AllActiveCategoryGroups.Count <= 1 || !string.IsNullOrEmpty(ViewModel.ActiveCategoryFilterId);
        int desiredCols = single ? 1 : (e.NewSize.Width >= 840.0 ? 3 : 2);
        if (desiredCols != _currentCategoryColumns)
        {
            RelayoutCategoryCards(animateFilterTransition: false);
        }
    }

    private void RelayoutCategoryCards(bool animateFilterTransition)
    {
        string? filterId = ViewModel.ActiveCategoryFilterId;
        var visibleList = new List<(CategoryGroupViewModel Vm, FrameworkElement Card)>();

        foreach (CategoryGroupViewModel groupVm in ViewModel.AllActiveCategoryGroups)
        {
            if (!_categoryCardPool.TryGetValue(groupVm.Id, out FrameworkElement? card))
                continue;

            bool isVisible = string.IsNullOrEmpty(filterId) || groupVm.Id == filterId;
            if (isVisible)
            {
                card.Visibility = Visibility.Visible;
                visibleList.Add((groupVm, card));
            }
            else
            {
                card.Visibility = Visibility.Collapsed;
            }
        }

        bool isSingleFocus = visibleList.Count <= 1;
        double avail = CategoriesHostGrid.ActualWidth > 0 ? CategoriesHostGrid.ActualWidth : 950.0;
        int cols = isSingleFocus ? 1 : (avail >= 840.0 ? 3 : 2);

        if (isSingleFocus)
        {
            CategoriesHostGrid.MaxWidth = 460;
            CategoriesHostGrid.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            CategoriesHostGrid.MaxWidth = double.PositiveInfinity;
            CategoriesHostGrid.HorizontalAlignment = HorizontalAlignment.Stretch;
        }

        if (_currentCategoryColumns != cols)
        {
            _currentCategoryColumns = cols;
            CategoriesHostGrid.ColumnDefinitions.Clear();
            for (int c = 0; c < cols; c++)
            {
                CategoriesHostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
        }

        int neededRows = Math.Max(1, (int)Math.Ceiling(visibleList.Count / (double)cols));
        while (CategoriesHostGrid.RowDefinitions.Count < neededRows)
        {
            CategoriesHostGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        while (CategoriesHostGrid.RowDefinitions.Count > neededRows)
        {
            CategoriesHostGrid.RowDefinitions.RemoveAt(CategoriesHostGrid.RowDefinitions.Count - 1);
        }

        for (int i = 0; i < visibleList.Count; i++)
        {
            FrameworkElement card = visibleList[i].Card;
            Grid.SetRow(card, i / cols);
            Grid.SetColumn(card, i % cols);

            if (animateFilterTransition)
            {
                AnimateCardEntrance(card);
            }
        }
    }

    private static void AnimateCardEntrance(FrameworkElement card)
    {
        try
        {
            Visual visual = ElementCompositionPreview.GetElementVisual(card);
            Compositor compositor = visual.Compositor;

            var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1.0f), new Vector2(0.30f, 1.0f));

            var opacityAnim = compositor.CreateScalarKeyFrameAnimation();
            opacityAnim.Duration = TimeSpan.FromMilliseconds(160);
            opacityAnim.InsertKeyFrame(0f, 0.35f);
            opacityAnim.InsertKeyFrame(1f, 1f, easing);

            var offsetAnim = compositor.CreateVector3KeyFrameAnimation();
            offsetAnim.Duration = TimeSpan.FromMilliseconds(160);
            offsetAnim.InsertKeyFrame(0f, new Vector3(0f, 8f, 0f));
            offsetAnim.InsertKeyFrame(1f, Vector3.Zero, easing);

            visual.StartAnimation("Opacity", opacityAnim);
            visual.StartAnimation("Translation", offsetAnim);
        }
        catch
        {
        }
    }

    private void InstallMinMaxWindowSubclass(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return;
        _subclassDelegate = WindowSubclassProc;
        SetWindowSubclass(hWnd, _subclassDelegate, MinSizeSubclassId, 0);
    }

    private void DetachMinMaxWindowSubclass()
    {
        if (_hWnd != IntPtr.Zero && _subclassDelegate is not null)
        {
            RemoveWindowSubclass(_hWnd, _subclassDelegate, MinSizeSubclassId);
            _subclassDelegate = null;
        }
    }

    private void ApplyInitialDpiAwareWindowSize(IntPtr hWnd)
    {
        WindowId windowId = Win32Interop.GetWindowIdFromWindow(hWnd);
        AppWindow appWindow = AppWindow.GetFromWindowId(windowId);
        DisplayArea displayArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);

        uint dpi = GetDpiForWindow(hWnd);
        double scale = dpi > 0 ? dpi / 96.0 : 1.0;

        int maxWorkW = Math.Max(640, displayArea.WorkArea.Width - (int)Math.Round(32 * scale));
        int maxWorkH = Math.Max(480, displayArea.WorkArea.Height - (int)Math.Round(32 * scale));

        int initialW = Math.Min((int)Math.Round(DefaultWindowDipWidth * scale), maxWorkW);
        int initialH = Math.Min((int)Math.Round(DefaultWindowDipHeight * scale), maxWorkH);

        appWindow.Resize(new SizeInt32(initialW, initialH));
    }

    private IntPtr WindowSubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam,
        nuint uIdSubclass,
        nuint dwRefData)
    {
        if (uMsg == WM_ERASEBKGND && _hDarkBrush != IntPtr.Zero && GetClientRect(hWnd, out RECT rc))
        {
            _ = FillRect(wParam, ref rc, _hDarkBrush);
            return (IntPtr)1;
        }

        if (uMsg == WM_GETMINMAXINFO && lParam != IntPtr.Zero)
        {
            IntPtr result = DefSubclassProc(hWnd, uMsg, wParam, lParam);

            uint dpi = GetDpiForWindow(hWnd);
            double scale = dpi > 0 ? dpi / 96.0 : 1.0;

            MINMAXINFO info = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            info.ptMinTrackSize.X = Math.Max(info.ptMinTrackSize.X, (int)Math.Round(MinWindowDipWidth * scale));
            info.ptMinTrackSize.Y = Math.Max(info.ptMinTrackSize.Y, (int)Math.Round(MinWindowDipHeight * scale));
            Marshal.StructureToPtr(info, lParam, fDeleteOld: false);

            return result;
        }

        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    private async Task InitializeViewModelAndWallpaperAsync()
    {
        try
        {
            await ViewModel.PreloadDeviceSettingsAsync();
            ApplyLocalWallpaper();
        }
        finally
        {
            _startupAppearanceReadyTcs.TrySetResult();
        }

        await ViewModel.InitializeAsync();
        ApplyLocalWallpaper();

        if (_liquidGlassInitialized && !_startupRevealStarted)
        {
            await RevealFromStartupGlassAsync();
        }
    }

    private async Task RevealFromStartupGlassAsync()
    {
        if (_startupRevealStarted) return;
        _startupRevealStarted = true;

        try
        {
            await Task.WhenAny(_windowUncloakedTcs.Task, Task.Delay(1350));

            // Breve pausa visible con el vidrio estable antes del deslizamiento suave.
            await Task.Delay(320);

            Compositor compositor = ElementCompositionPreview.GetElementVisual(StartupLoadingOverlay).Compositor;
            var iconFadeEase = compositor.CreateCubicBezierEasingFunction(new Vector2(0.33f, 0.0f), new Vector2(0.20f, 1.0f));
            var unlockSlideEase = compositor.CreateCubicBezierEasingFunction(new Vector2(0.28f, 0.08f), new Vector2(0.22f, 1.0f));

            long revealStartMs = _startupSw.ElapsedMilliseconds;
            StopStartupPulseAnimation();

            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            var batchDone = new TaskCompletionSource();
            batch.Completed += (_, _) => batchDone.TrySetResult();

            Visual iconVisual = ElementCompositionPreview.GetElementVisual(StartupIconHost);
            iconVisual.CenterPoint = new Vector3(42.0f, 42.0f, 0.0f);
            var iconOpacityAnim = compositor.CreateScalarKeyFrameAnimation();
            iconOpacityAnim.InsertKeyFrame(1.0f, 0.0f, iconFadeEase);
            iconOpacityAnim.Duration = TimeSpan.FromMilliseconds(500);
            iconVisual.StartAnimation("Opacity", iconOpacityAnim);

            var iconScaleAnim = compositor.CreateVector3KeyFrameAnimation();
            iconScaleAnim.InsertKeyFrame(1.0f, new Vector3(0.92f, 0.92f, 1.0f), iconFadeEase);
            iconScaleAnim.Duration = TimeSpan.FromMilliseconds(500);
            iconVisual.StartAnimation("Scale", iconScaleAnim);

            Visual overlayVisual = ElementCompositionPreview.GetElementVisual(StartupLoadingOverlay);
            float slideDistance = (float)Math.Max(RootGrid.ActualHeight + 28.0, 900.0);
            var slideAnim = compositor.CreateVector3KeyFrameAnimation();
            slideAnim.InsertKeyFrame(0.0f, Vector3.Zero);
            slideAnim.InsertKeyFrame(1.0f, new Vector3(0.0f, -slideDistance, 0.0f), unlockSlideEase);
            slideAnim.Duration = TimeSpan.FromMilliseconds(1200);
            overlayVisual.StartAnimation("Offset", slideAnim);

            batch.End();
            await Task.WhenAny(batchDone.Task, Task.Delay(1500));
            LiquidGlassSurface.RecordDiag($"StartupSlideUp(dt={_startupSw.ElapsedMilliseconds - revealStartMs}ms): OK(dist={slideDistance:F0})");
        }
        catch
        {
        }
        finally
        {
            StopStartupPulseAnimation();
            StartupLoadingOverlay.Visibility = Visibility.Collapsed;
            ElementCompositionPreview.GetElementVisual(StartupLoadingOverlay).Offset = Vector3.Zero;
            ElementCompositionPreview.GetElementVisual(WorkspaceRootGrid).Opacity = 1.0f;
            ElementCompositionPreview.GetElementVisual(LoginRootGrid).Opacity = 1.0f;
            LiquidGlassSurface.FlushDiagnosticLog();
        }
    }

    private void ApplyLocalWallpaper()
    {
        DimmingOverlay.Opacity = Math.Clamp(ViewModel.DeviceSettings.WallpaperDimming, 0.10, 1.00);
        float blurPx = (float)(Math.Clamp(ViewModel.DeviceSettings.WallpaperBlur, 0.0, 1.0) * 44.0);
        LiquidGlassSurface.UpdateWallpaperBlur(WallpaperBlurHost, blurPx);

        string customPath = ViewModel.DeviceSettings.LocalWallpaperPath;
        string? targetPath = null;
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
        {
            targetPath = customPath;
        }
        else
        {
            string defaultPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "default_pc_dark.png");
            if (File.Exists(defaultPath))
            {
                targetPath = defaultPath;
            }
        }

        // Evita recargar y decodificar BitmapImage cuando la ruta no cambió (elimina el parpadeo negro al cerrar Ajustes).
        if (targetPath is not null && !string.Equals(_loadedWallpaperPath, targetPath, StringComparison.OrdinalIgnoreCase))
        {
            _loadedWallpaperPath = targetPath;
            BitmapImage bmp = LoadOptimizedBitmap(targetPath);
            bmp.ImageOpened += (_, _) => _wallpaperReadyTcs.TrySetResult();
            bmp.ImageFailed += (_, _) => _wallpaperReadyTcs.TrySetResult();
            WallpaperImage.Source = bmp;
        }
        else if (targetPath is null)
        {
            _wallpaperReadyTcs.TrySetResult();
        }
    }

    private static BitmapImage LoadOptimizedBitmap(string filePath)
    {
        var bmp = new BitmapImage
        {
            DecodePixelType = DecodePixelType.Logical,
            DecodePixelWidth = 1440,
            UriSource = new Uri(filePath)
        };
        return bmp;
    }

    private async void OnLoginSubmitClick(object sender, RoutedEventArgs e)
        => await SubmitLoginAsync();

    private async void OnLoginInputPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;

        e.Handled = true;
        if (ReferenceEquals(sender, LoginEmailBox) && string.IsNullOrEmpty(LoginPasswordBox.Password))
        {
            LoginPasswordBox.Focus(FocusState.Programmatic);
            return;
        }

        await SubmitLoginAsync();
    }

    private async Task SubmitLoginAsync()
    {
        if (_isLoggingIn) return;
        _isLoggingIn = true;
        LoginConnectBtn.IsEnabled = false;
        LoginConnectBtn.Content = "Conectando...";

        try
        {
            await ViewModel.LoginWithEmailPasswordAsync(LoginEmailBox.Text, LoginPasswordBox.Password);
        }
        finally
        {
            LoginConnectBtn.Content = "Conectar";
            LoginConnectBtn.IsEnabled = true;
            _isLoggingIn = false;
        }
    }

    private async void OnLogoutClick(object sender, RoutedEventArgs e)
    {
        LoginPasswordBox.Password = string.Empty;
        await ViewModel.LogoutAndResetAsync();
    }

    private void OnSelectTodayClick(object sender, RoutedEventArgs e)
        => ViewModel.SelectToday();

    private void OnSelectYesterdayClick(object sender, RoutedEventArgs e)
        => ViewModel.SelectYesterday();

    private double _lastWorkspaceScrollY;
    private bool _isTopHeaderHidden;

    private void OnWorkspaceScrollViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
    {
        if (ViewModel.IsStatsViewActive) return;

        double y = WorkspaceScrollViewer.VerticalOffset;
        double maxScroll = WorkspaceScrollViewer.ScrollableHeight;

        if (y <= 20)
        {
            SetTopHeaderHidden(false);
            _lastWorkspaceScrollY = y;
            return;
        }

        if (maxScroll > 60 && y >= maxScroll - 24)
        {
            _lastWorkspaceScrollY = y;
            return;
        }

        double delta = y - _lastWorkspaceScrollY;
        if (delta > 14 && y > 48)
        {
            SetTopHeaderHidden(true);
            _lastWorkspaceScrollY = y;
        }
        else if (delta < -20)
        {
            SetTopHeaderHidden(false);
            _lastWorkspaceScrollY = y;
        }
    }

    private void SetTopHeaderHidden(bool hide)
    {
        if (_isTopHeaderHidden == hide) return;
        _isTopHeaderHidden = hide;

        TopHeaderBarGrid.IsHitTestVisible = !hide;
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = new Duration(TimeSpan.FromMilliseconds(220));

        var opAnim = new DoubleAnimation { To = hide ? 0.0 : 1.0, Duration = dur, EasingFunction = easing };
        Storyboard.SetTarget(opAnim, TopHeaderBarGrid);
        Storyboard.SetTargetProperty(opAnim, "Opacity");

        var yAnim = new DoubleAnimation { To = hide ? -78.0 : 0.0, Duration = dur, EasingFunction = easing };
        Storyboard.SetTarget(yAnim, TopHeaderTranslate);
        Storyboard.SetTargetProperty(yAnim, "Y");

        var edgeAnim = new DoubleAnimation { To = hide ? 0.0 : 1.0, Duration = dur, EasingFunction = easing };
        Storyboard.SetTarget(edgeAnim, TopEdgeBlurHost);
        Storyboard.SetTargetProperty(edgeAnim, "Opacity");

        var sb = new Storyboard();
        sb.Children.Add(opAnim);
        sb.Children.Add(yAnim);
        sb.Children.Add(edgeAnim);
        sb.Begin();
    }

    private void OnClearCategoryFilterClick(object sender, RoutedEventArgs e)
    {
        SetTopHeaderHidden(false);
        ViewModel.ToggleCategoryFilter(null);
    }

    private void OnCategoryHeaderFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string categoryId })
        {
            SetTopHeaderHidden(false);
            ViewModel.ToggleCategoryFilter(categoryId);
        }
    }

    private void OnToggleStatsViewClick(object sender, RoutedEventArgs e)
    {
        SetTopHeaderHidden(false);
        ViewModel.ToggleStatsView();
        WorkspaceScrollViewer.ChangeView(0, 0, 1, disableAnimation: true);
    }

    private void RenderWindowsStatsView()
    {
        StatsContentPanel.Children.Clear();
        bool isMonth = ViewModel.StatsPeriodIsMonth;
        var (items, totalCompletions, activeDays, totalDays, topName, periodTitle, periodSubtitle, canGoNext) = ViewModel.BuildActivityStats(isMonth);

        var headerGrid = new Grid { ColumnSpacing = 12 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        titleRow.Children.Add(CreatePreScaledIconElement(SolarSystemIcons.Chart16, ColorHelper.FromArgb(255, 184, 245, 0), 16, 1.7));
        titleRow.Children.Add(new TextBlock
        {
            Text = "ESTADÍSTICAS DE ACTIVIDAD",
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            CharacterSpacing = 80,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 242, 244, 247)),
            VerticalAlignment = VerticalAlignment.Center
        });
        titleStack.Children.Add(titleRow);
        if (!string.IsNullOrWhiteSpace(periodSubtitle))
        {
            titleStack.Children.Add(new TextBlock
            {
                Text = periodSubtitle,
                FontSize = 12,
                Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
            });
        }

        Button CreatePeriodPill(string label, bool targetMonth)
        {
            bool active = isMonth == targetMonth;
            var btn = new Button
            {
                Content = label,
                Height = 30,
                Padding = new Thickness(16, 0, 16, 0),
                Style = (Style)Application.Current.Resources["LiquidPillSegmentButtonStyle"],
                Background = new SolidColorBrush(active ? ColorHelper.FromArgb(255, 184, 245, 0) : ColorHelper.FromArgb(0, 0, 0, 0)),
                Foreground = new SolidColorBrush(active ? ColorHelper.FromArgb(255, 13, 14, 18) : ColorHelper.FromArgb(255, 165, 171, 186)),
                FontSize = 12.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            };
            btn.Click += (_, _) => ViewModel.SetStatsPeriod(targetMonth);
            return btn;
        }

        var toggleBorder = new Border
        {
            CornerRadius = new CornerRadius(18),
            Background = new SolidColorBrush(ColorHelper.FromArgb(92, 13, 14, 18)),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(30, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children = { CreatePeriodPill("Semana", false), CreatePeriodPill("Mes", true) }
            }
        };

        Grid.SetColumn(titleStack, 0);
        Grid.SetColumn(toggleBorder, 1);
        headerGrid.Children.Add(titleStack);
        headerGrid.Children.Add(toggleBorder);

        var navRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var prevBtn = new Button
        {
            Width = 30,
            Height = 30,
            Padding = new Thickness(0),
            Style = (Style)Application.Current.Resources["LiquidCircleButtonStyle"],
            Background = new SolidColorBrush(ColorHelper.FromArgb(26, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(40, 255, 255, 255)),
            Content = CreateSolarIconElement("M14.5 6L8.5 12L14.5 18", ColorHelper.FromArgb(255, 242, 244, 247), 14, 1.8)
        };
        prevBtn.Click += (_, _) => ViewModel.StepStatsPeriod(-1);

        var periodTitleBlock = new TextBlock
        {
            Text = periodTitle,
            FontSize = 14,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 242, 244, 247)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var nextBtn = new Button
        {
            Width = 30,
            Height = 30,
            Padding = new Thickness(0),
            IsEnabled = canGoNext,
            Style = (Style)Application.Current.Resources["LiquidCircleButtonStyle"],
            Background = new SolidColorBrush(ColorHelper.FromArgb(canGoNext ? (byte)26 : (byte)12, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(canGoNext ? (byte)40 : (byte)18, 255, 255, 255)),
            Content = CreateSolarIconElement("M9.5 6L15.5 12L9.5 18", ColorHelper.FromArgb(255, 242, 244, 247), 14, 1.8)
        };
        nextBtn.Click += (_, _) => ViewModel.StepStatsPeriod(1);

        Grid.SetColumn(prevBtn, 0);
        Grid.SetColumn(periodTitleBlock, 1);
        Grid.SetColumn(nextBtn, 2);
        navRow.Children.Add(prevBtn);
        navRow.Children.Add(periodTitleBlock);
        navRow.Children.Add(nextBtn);

        var headerContainer = new StackPanel { Spacing = 2 };
        headerContainer.Children.Add(headerGrid);
        headerContainer.Children.Add(navRow);

        StatsContentPanel.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(24),
            Background = (Brush)Application.Current.Resources["SurfaceContainerBrush"],
            BorderBrush = (Brush)Application.Current.Resources["OutlineVariantBrush"],
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 16, 20, 14),
            Child = headerContainer
        });

        var kpiGrid = new Grid { ColumnSpacing = 14 };
        kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Border BuildKpiCard(string label, string value, bool accent = false)
        {
            var stack = new StackPanel { Spacing = 4 };
            stack.Children.Add(new TextBlock
            {
                Text = label.ToUpperInvariant(),
                FontSize = 10.5,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                CharacterSpacing = 70,
                Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
            });
            stack.Children.Add(new TextBlock
            {
                Text = value,
                FontSize = 20,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = new SolidColorBrush(accent ? ColorHelper.FromArgb(255, 184, 245, 0) : ColorHelper.FromArgb(255, 242, 244, 247)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            return new Border
            {
                CornerRadius = new CornerRadius(20),
                Background = (Brush)Application.Current.Resources["SurfaceContainerBrush"],
                BorderBrush = (Brush)Application.Current.Resources["OutlineVariantBrush"],
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 14, 18, 14),
                Child = stack
            };
        }

        var kpi1 = BuildKpiCard("Completadas", totalCompletions.ToString(), accent: true);
        var kpi2 = BuildKpiCard("Días activos", $"{activeDays}/{totalDays}");
        Grid.SetColumn(kpi1, 0);
        Grid.SetColumn(kpi2, 1);
        kpiGrid.Children.Add(kpi1);
        kpiGrid.Children.Add(kpi2);
        StatsContentPanel.Children.Add(kpiGrid);

        var listStack = new StackPanel { Spacing = 12 };
        listStack.Children.Add(CreateModalSectionHeader("ACTIVIDADES"));

        if (items.Count == 0 || totalCompletions == 0)
        {
            listStack.Children.Add(new TextBlock
            {
                Text = "Todavía no hay completaciones registradas en este período.",
                FontSize = 13,
                Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166)),
                Margin = new Thickness(0, 4, 0, 4)
            });
        }
        else
        {
            foreach (ActivityStatBarItem item in items)
            {
                var rowStack = new StackPanel { Spacing = 7 };
                var topRow = new Grid { ColumnSpacing = 10 };
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var iconBadge = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(15),
                    Background = new SolidColorBrush(ColorHelper.FromArgb(item.Count > 0 ? (byte)32 : (byte)18, 184, 245, 0)),
                    Child = CreatePreScaledIconElement(
                        item.SolarIconPath16,
                        item.Count > 0 ? ColorHelper.FromArgb(255, 184, 245, 0) : ColorHelper.FromArgb(255, 130, 136, 150),
                        15,
                        1.65)
                };

                var labelStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
                labelStack.Children.Add(new TextBlock
                {
                    Text = item.Name,
                    FontSize = 13.5,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 242, 244, 247)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                labelStack.Children.Add(new TextBlock
                {
                    Text = item.CategoryName,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
                });

                var countBadge = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Background = new SolidColorBrush(item.Count > 0 ? ColorHelper.FromArgb(30, 184, 245, 0) : ColorHelper.FromArgb(16, 255, 255, 255)),
                    Padding = new Thickness(10, 4, 10, 4),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = item.Count == 1 ? "1 vez" : $"{item.Count} veces",
                        FontSize = 12,
                        FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                        Foreground = new SolidColorBrush(item.Count > 0 ? ColorHelper.FromArgb(255, 184, 245, 0) : ColorHelper.FromArgb(255, 130, 136, 150))
                    }
                };

                Grid.SetColumn(iconBadge, 0);
                Grid.SetColumn(labelStack, 1);
                Grid.SetColumn(countBadge, 2);
                topRow.Children.Add(iconBadge);
                topRow.Children.Add(labelStack);
                topRow.Children.Add(countBadge);

                // Contador visual por bloquecitos (1 bloque encendido por cada vez realizada)
                int totalSlots = Math.Max(totalDays, item.Count);
                const int maxPerRow = 16;
                var blocksRowsPanel = new StackPanel { Spacing = 4 };
                for (int start = 0; start < totalSlots; start += maxPerRow)
                {
                    int rowCount = Math.Min(maxPerRow, totalSlots - start);
                    var blockRowStack = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 4
                    };
                    for (int idx = start; idx < start + rowCount; idx++)
                    {
                        bool filled = idx < item.Count;
                        blockRowStack.Children.Add(new Border
                        {
                            Width = 10,
                            Height = 10,
                            CornerRadius = new CornerRadius(3),
                            Background = new SolidColorBrush(filled
                                ? ColorHelper.FromArgb(255, 184, 245, 0)
                                : ColorHelper.FromArgb(26, 255, 255, 255)),
                            BorderBrush = new SolidColorBrush(filled
                                ? ColorHelper.FromArgb(140, 184, 245, 0)
                                : ColorHelper.FromArgb(18, 255, 255, 255)),
                            BorderThickness = new Thickness(1)
                        });
                    }
                    blocksRowsPanel.Children.Add(blockRowStack);
                }

                rowStack.Children.Add(topRow);
                rowStack.Children.Add(blocksRowsPanel);

                listStack.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Background = new SolidColorBrush(ColorHelper.FromArgb(52, 13, 14, 18)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(22, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 11, 14, 11),
                    Child = rowStack
                });
            }
        }

        StatsContentPanel.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(24),
            Background = (Brush)Application.Current.Resources["SurfaceContainerBrush"],
            BorderBrush = (Brush)Application.Current.Resources["OutlineVariantBrush"],
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 18, 20, 18),
            Child = listStack
        });
    }

    private async void OnForceSyncClick(object sender, RoutedEventArgs e)
        => await ViewModel.ForceCloudSyncAsync();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DashboardViewModel.InspectedActivity))
        {
            bool isOpen = ViewModel.InspectedActivity is not null;
            bool openingFromClosed = isOpen && !_wasInspectorOpen;
            _wasInspectorOpen = isOpen;
            RefreshInspectorMarkdown(resetScroll: true);
            if (openingFromClosed)
            {
                AnimateInspectorEntranceFromLeft();
            }
        }
        else if (e.PropertyName == nameof(DashboardViewModel.InspectedActivityMarkdown))
        {
            RefreshInspectorMarkdown(resetScroll: false);
        }
        else if (e.PropertyName == nameof(DashboardViewModel.LoginErrorText))
        {
            LoginErrorTextBlock.Visibility = string.IsNullOrWhiteSpace(ViewModel.LoginErrorText)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
    }

    private void RefreshInspectorMarkdown(bool resetScroll)
    {
        bool hasAttachments = ViewModel.InspectedActivityAttachments.Count > 0;
        InspectorAttachmentsList.Visibility = hasAttachments ? Visibility.Visible : Visibility.Collapsed;
        InspectorBodyContent.Padding = hasAttachments ? new Thickness(0, 0, 0, 12) : new Thickness(0);
        InspectorBodyContent.Spacing = hasAttachments ? 12 : 0;

        double savedOffset = InspectorScrollViewer.VerticalOffset;
        double minHeight = Math.Max(420, InspectorScrollViewer.ViewportHeight - (hasAttachments ? 72 : 0));
        InspectorMarkdownHost.Content = MinimalMarkdownRenderer.Build(
            ViewModel.InspectedActivity?.MarkdownContent,
            lineIdx => _ = ToggleInspectedMarkdownTaskAsync(lineIdx),
            containerPadding: new Thickness(20, 78, 20, 20),
            minHeight: minHeight);
        InspectorRootGrid.UpdateLayout();
        if (resetScroll)
        {
            InspectorScrollViewer.ChangeView(0, 0, 1, disableAnimation: true);
        }
        else if (savedOffset > 0)
        {
            InspectorScrollViewer.ChangeView(0, savedOffset, 1, disableAnimation: true);
        }
        UpdateInspectorScrollBlurVisibility();
    }

    private void AnimateInspectorEntranceFromLeft()
    {
        try
        {
            ElementCompositionPreview.SetIsTranslationEnabled(InspectorRootGrid, true);
            Visual visual = ElementCompositionPreview.GetElementVisual(InspectorRootGrid);
            Compositor compositor = visual.Compositor;

            var slideEase = compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1.0f), new Vector2(0.30f, 1.0f));
            var fadeEase = compositor.CreateCubicBezierEasingFunction(new Vector2(0.20f, 0.0f), new Vector2(0.20f, 1.0f));

            var opacityAnim = compositor.CreateScalarKeyFrameAnimation();
            opacityAnim.Duration = TimeSpan.FromMilliseconds(300);
            opacityAnim.InsertKeyFrame(0.0f, 0.0f);
            opacityAnim.InsertKeyFrame(0.38f, 1.0f, fadeEase);
            opacityAnim.InsertKeyFrame(1.0f, 1.0f);

            var translationAnim = compositor.CreateVector3KeyFrameAnimation();
            translationAnim.Duration = TimeSpan.FromMilliseconds(320);
            translationAnim.InsertKeyFrame(0.0f, new Vector3(-340.0f, 0.0f, 0.0f));
            translationAnim.InsertKeyFrame(1.0f, Vector3.Zero, slideEase);

            visual.StartAnimation("Opacity", opacityAnim);
            visual.StartAnimation("Translation", translationAnim);
        }
        catch
        {
        }
    }

    private async Task ToggleInspectedMarkdownTaskAsync(int lineIndex)
    {
        if (ViewModel.InspectedActivity is not ActivityItem activity) return;

        string normalized = MinimalMarkdownRenderer.NormalizeLineEndings(activity.MarkdownContent);
        string updated = MinimalMarkdownRenderer.ToggleTaskAtLine(normalized, lineIndex);
        if (string.Equals(updated, normalized, StringComparison.Ordinal)) return;

        await ViewModel.UpdateActivityMarkdownAsync(activity, updated);
    }

    private void OnInspectorScrollMetricsChanged(object sender, SizeChangedEventArgs e)
    {
        if (InspectorMarkdownHost.Content is FrameworkElement mdRoot && InspectorScrollViewer.ViewportHeight > 120)
        {
            bool hasAttachments = ViewModel.InspectedActivityAttachments.Count > 0;
            double targetMin = Math.Max(220, InspectorScrollViewer.ViewportHeight - (hasAttachments ? 72 : 0));
            if (Math.Abs(mdRoot.MinHeight - targetMin) > 2)
            {
                mdRoot.MinHeight = targetMin;
            }
        }
        UpdateInspectorScrollBlurVisibility();
    }

    private void UpdateInspectorScrollBlurVisibility()
    {
        Visibility edgeVis = InspectorScrollViewer.ScrollableHeight > 1.0
            ? Visibility.Visible
            : Visibility.Collapsed;
        InspectorTopEdgeBlurHost.Visibility = edgeVis;
        InspectorBottomEdgeBlurHost.Visibility = edgeVis;
    }

    private void OnOpenReadOnlyMarkdownClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ActivityItem activity })
        {
            bool wasAlreadySame = ReferenceEquals(ViewModel.InspectedActivity, activity);
            ViewModel.OpenReadOnlyInspector(activity);
            if (wasAlreadySame)
            {
                RefreshInspectorMarkdown(resetScroll: true);
            }
        }
    }

    private async void OnEditInspectedActivityClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.InspectedActivity is ActivityItem activity)
        {
            await ShowActivityEditorDialogAsync(existing: activity, preselectedCategoryId: activity.CategoryId);
        }
    }

    private void OnCloseInspectorClick(object sender, RoutedEventArgs e)
        => ViewModel.CloseReadOnlyInspector();

    private async void OnActivityToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ActivityRowViewModel row })
        {
            await ViewModel.ToggleActivityCompletionAsync(row);
        }
    }

    private async void OnNewActivityClick(object sender, RoutedEventArgs e)
        => await ShowActivityEditorDialogAsync(existing: null, preselectedCategoryId: null);

    private async void OnAddActivityInCategoryClick(object sender, RoutedEventArgs e)
    {
        string? categoryId = (sender as Button)?.Tag as string;
        await ShowActivityEditorDialogAsync(existing: null, preselectedCategoryId: categoryId);
    }

    private async void OnEditActivityClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ActivityItem activity })
        {
            await ShowActivityEditorDialogAsync(existing: activity, preselectedCategoryId: activity.CategoryId);
        }
    }

    private async Task ShowActivityEditorDialogAsync(ActivityItem? existing, string? preselectedCategoryId)
    {
        bool showModeSwitcher = existing is null && preselectedCategoryId is null;
        bool isCategoryMode = false;

        TextBox nameBox = CreateDarkGlassTextBox("Nombre de la actividad", existing?.Name ?? string.Empty);

        var activeCategories = ViewModel.AllCategories.Where(c => !c.IsArchived).OrderBy(c => c.Order).ToList();
        string initialCatId = existing?.CategoryId ?? preselectedCategoryId ?? activeCategories.FirstOrDefault()?.Id ?? string.Empty;

        var categoryCombo = new ComboBox
        {
            RequestedTheme = ElementTheme.Dark,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(ColorHelper.FromArgb(90, 13, 14, 18)),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(38, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 242, 244, 247)),
            FontSize = 13.5,
            Padding = new Thickness(12, 8, 12, 8),
            ItemsSource = activeCategories,
            DisplayMemberPath = "Name",
            SelectedValuePath = "Id",
            SelectedValue = initialCatId
        };

        var selectedCatIconBadge = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            Background = new SolidColorBrush(ColorHelper.FromArgb(38, 184, 245, 0)),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(88, 184, 245, 0)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };

        void RefreshSelectedCategoryBadge()
        {
            CategoryItem? chosen = categoryCombo.SelectedItem as CategoryItem;
            string iconKey = chosen is not null ? SolarCategoryIcons.ResolveIconKey(chosen) : "widget";
            selectedCatIconBadge.Child = CreateSolarIconElement(
                SolarCategoryIcons.GetPath(iconKey),
                ColorHelper.FromArgb(255, 184, 245, 0),
                17,
                1.75);
        }

        RefreshSelectedCategoryBadge();
        categoryCombo.SelectionChanged += (_, _) => RefreshSelectedCategoryBadge();

        var catSelectRow = new Grid { ColumnSpacing = 10 };
        catSelectRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        catSelectRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(selectedCatIconBadge, 0);
        Grid.SetColumn(categoryCombo, 1);
        catSelectRow.Children.Add(selectedCatIconBadge);
        catSelectRow.Children.Add(categoryCombo);

        var activityErrorText = new TextBlock
        {
            Text = string.Empty,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 248, 113, 113)),
            Visibility = Visibility.Collapsed,
            TextWrapping = TextWrapping.Wrap
        };

        var mainInfoStack = new StackPanel { Spacing = 10 };
        mainInfoStack.Children.Add(CreateModalSectionHeader("ACTIVIDAD"));
        mainInfoStack.Children.Add(nameBox);
        mainInfoStack.Children.Add(catSelectRow);
        mainInfoStack.Children.Add(activityErrorText);

        // Sección Markdown: escritura directa, importación/exportación .md y vista previa minimalista.
        TextBox markdownBox = CreateDarkGlassTextBox(
            "Rutina o notas en Markdown (# Título, **negrita**, - [ ] tarea)...",
            MinimalMarkdownRenderer.NormalizeLineEndings(existing?.MarkdownContent),
            multiline: true);

        bool markdownFocusedOnce = false;
        markdownBox.GotFocus += (_, _) =>
        {
            if (markdownFocusedOnce) return;
            markdownFocusedOnce = true;
            DispatcherQueue.TryEnqueue(() =>
            {
                int end = markdownBox.Text?.Length ?? 0;
                markdownBox.SelectionStart = end;
                markdownBox.SelectionLength = 0;
            });
        };

        var markdownSlot = new Border
        {
            Child = markdownBox
        };

        var mdStatusText = new TextBlock
        {
            Text = string.Empty,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166)),
            TextWrapping = TextWrapping.Wrap
        };

        bool isPreviewMode = false;
        Button addCheckboxBtn = CreateGlassPillButton("+ ☐");
        addCheckboxBtn.Padding = new Thickness(9, 5, 9, 5);
        addCheckboxBtn.FontSize = 11.5;
        ToolTipService.SetToolTip(addCheckboxBtn, "Insertar checkbox Markdown");

        Button importMdBtn = CreateGlassPillButton("Cargar .md");
        importMdBtn.Padding = new Thickness(10, 5, 10, 5);
        importMdBtn.FontSize = 11.5;

        Button exportMdBtn = CreateGlassPillButton("Guardar .md");
        exportMdBtn.Padding = new Thickness(10, 5, 10, 5);
        exportMdBtn.FontSize = 11.5;

        Button previewToggleBtn = CreateGlassPillButton("Vista previa");
        previewToggleBtn.Padding = new Thickness(10, 5, 10, 5);
        previewToggleBtn.FontSize = 11.5;

        void RefreshMarkdownPreview()
        {
            string normalized = MinimalMarkdownRenderer.NormalizeLineEndings(markdownBox.Text);
            markdownSlot.Child = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(ColorHelper.FromArgb(88, 13, 14, 18)),
                BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(32, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(0),
                MinHeight = 156,
                Child = MinimalMarkdownRenderer.Build(
                    normalized,
                    lineIdx =>
                    {
                        markdownBox.Text = MinimalMarkdownRenderer.ToggleTaskAtLine(markdownBox.Text, lineIdx);
                        RefreshMarkdownPreview();
                    },
                    containerPadding: new Thickness(12),
                    minHeight: 156)
            };
        }

        addCheckboxBtn.Click += (_, _) =>
        {
            if (isPreviewMode)
            {
                isPreviewMode = false;
                markdownSlot.Child = markdownBox;
                previewToggleBtn.Content = "Vista previa";
            }

            string current = MinimalMarkdownRenderer.NormalizeLineEndings(markdownBox.Text);
            int caret = Math.Clamp(markdownBox.SelectionStart, 0, current.Length);
            bool needLeadingNewline = caret > 0 && current[caret - 1] != '\n';
            string insertion = (needLeadingNewline ? "\n" : string.Empty) + "- [ ] ";
            markdownBox.Text = current.Insert(caret, insertion);
            markdownBox.SelectionStart = caret + insertion.Length;
            markdownBox.SelectionLength = 0;
            markdownBox.Focus(FocusState.Programmatic);
        };

        previewToggleBtn.Click += (_, _) =>
        {
            isPreviewMode = !isPreviewMode;
            if (isPreviewMode)
            {
                RefreshMarkdownPreview();
                previewToggleBtn.Content = "Editar";
            }
            else
            {
                markdownSlot.Child = markdownBox;
                previewToggleBtn.Content = "Vista previa";
            }
            ModalBodyHost.UpdateLayout();
            UpdateModalScrollBlurVisibility();
        };

        importMdBtn.Click += async (_, _) =>
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".md");
            picker.FileTypeFilter.Add(".markdown");
            picker.FileTypeFilter.Add(".txt");
            InitializeWithWindow.Initialize(picker, _hWnd);

            var file = await picker.PickSingleFileAsync();
            if (file is null) return;

            try
            {
                string raw = await File.ReadAllTextAsync(file.Path, Encoding.UTF8);
                markdownBox.Text = MinimalMarkdownRenderer.NormalizeLineEndings(raw);
                if (string.IsNullOrWhiteSpace(nameBox.Text))
                {
                    nameBox.Text = System.IO.Path.GetFileNameWithoutExtension(file.Name);
                }
                if (isPreviewMode)
                {
                    RefreshMarkdownPreview();
                }
                mdStatusText.Text = $"Archivo cargado: {file.Name}";
                mdStatusText.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 184, 245, 0));
            }
            catch (Exception ex)
            {
                mdStatusText.Text = $"No se pudo leer el archivo: {ex.Message}";
                mdStatusText.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 248, 113, 113));
            }
        };

        exportMdBtn.Click += async (_, _) =>
        {
            var picker = new FileSavePicker();
            picker.FileTypeChoices.Add("Markdown", [".md"]);
            picker.SuggestedFileName = string.IsNullOrWhiteSpace(nameBox.Text) ? "actividad" : nameBox.Text.Trim();
            InitializeWithWindow.Initialize(picker, _hWnd);

            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            try
            {
                string normalized = MinimalMarkdownRenderer.NormalizeLineEndings(markdownBox.Text);
                await File.WriteAllTextAsync(file.Path, normalized, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                mdStatusText.Text = $"Exportado: {file.Name}";
                mdStatusText.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 184, 245, 0));
            }
            catch (Exception ex)
            {
                mdStatusText.Text = $"Error al exportar: {ex.Message}";
                mdStatusText.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 248, 113, 113));
            }
        };

        var mdHeaderRow = new Grid { ColumnSpacing = 8 };
        mdHeaderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mdHeaderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock mdHeaderLabel = CreateModalSectionHeader("MARKDOWN (.MD)");
        mdHeaderLabel.VerticalAlignment = VerticalAlignment.Center;
        var mdToolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { addCheckboxBtn, importMdBtn, exportMdBtn, previewToggleBtn }
        };
        Grid.SetColumn(mdHeaderLabel, 0);
        Grid.SetColumn(mdToolbar, 1);
        mdHeaderRow.Children.Add(mdHeaderLabel);
        mdHeaderRow.Children.Add(mdToolbar);

        var markdownStack = new StackPanel { Spacing = 8 };
        markdownStack.Children.Add(mdHeaderRow);
        markdownStack.Children.Add(markdownSlot);
        markdownStack.Children.Add(mdStatusText);

        var attachmentsList = existing?.Attachments.ToList() ?? [];
        var attachmentsStatus = new TextBlock
        {
            Text = attachmentsList.Count > 0 ? $"{attachmentsList.Count} adjuntos" : string.Empty,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
        };
        var attachmentsItemsPanel = new StackPanel { Spacing = 6 };

        void RebuildAttachmentChips()
        {
            attachmentsItemsPanel.Children.Clear();
            foreach (AttachmentItem att in attachmentsList.ToList())
            {
                var chipRow = new Grid { ColumnSpacing = 8 };
                chipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                chipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var chipName = new TextBlock
                {
                    Text = att.Name,
                    FontSize = 12,
                    Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 232, 236, 244)),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Button removeAttBtn = CreateGlassPillButton("Quitar", isDanger: true);
                removeAttBtn.Padding = new Thickness(9, 4, 9, 4);
                removeAttBtn.FontSize = 11;
                removeAttBtn.Click += (_, _) =>
                {
                    attachmentsList.Remove(att);
                    attachmentsStatus.Text = attachmentsList.Count > 0 ? $"{attachmentsList.Count} adjuntos" : string.Empty;
                    RebuildAttachmentChips();
                };

                Grid.SetColumn(chipName, 0);
                Grid.SetColumn(removeAttBtn, 1);
                chipRow.Children.Add(chipName);
                chipRow.Children.Add(removeAttBtn);
                attachmentsItemsPanel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = new SolidColorBrush(ColorHelper.FromArgb(62, 13, 14, 18)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(24, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 6, 8, 6),
                    Child = chipRow
                });
            }
        }
        RebuildAttachmentChips();

        Button uploadBtn = CreateGlassPillButton("Adjuntar archivo (Storage)...");
        uploadBtn.HorizontalAlignment = HorizontalAlignment.Left;
        uploadBtn.Click += async (_, _) =>
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".pdf");
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".webp");
            InitializeWithWindow.Initialize(picker, _hWnd);

            var file = await picker.PickSingleFileAsync();
            if (file is null) return;

            string? token = await ViewModel.AuthService.GetValidIdTokenAsync(ViewModel.DeviceSettings, ViewModel.CacheStore);
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(ViewModel.AuthService.CurrentUid))
            {
                return;
            }

            attachmentsStatus.Text = "Subiendo...";
            var (uploaded, error) = await ViewModel.StorageService.UploadAttachmentAsync(
                FirebaseAuthRestService.DefaultStorageBucket,
                ViewModel.AuthService.CurrentUid,
                token,
                existing?.Id ?? "draft",
                file.Path);

            if (uploaded is not null)
            {
                attachmentsList.Add(uploaded);
                attachmentsStatus.Text = uploaded.Name;
                RebuildAttachmentChips();
            }
            else
            {
                attachmentsStatus.Text = error ?? "Error";
            }
        };

        var attachmentsStack = new StackPanel { Spacing = 8 };
        attachmentsStack.Children.Add(CreateModalSectionHeader("ADJUNTOS"));
        attachmentsStack.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { uploadBtn, attachmentsStatus }
        });
        attachmentsStack.Children.Add(attachmentsItemsPanel);

        var activityViewPanel = new StackPanel { Spacing = 12, UseLayoutRounding = true };
        activityViewPanel.Children.Add(CreateModalSectionCard(mainInfoStack));
        activityViewPanel.Children.Add(CreateModalSectionCard(markdownStack));
        activityViewPanel.Children.Add(CreateModalSectionCard(attachmentsStack));

        // Pestaña Categoría: creación limpia + gestión de íconos y archivado seguro.
        TextBox newCatBox = CreateDarkGlassTextBox("Nombre de la categoría...");
        string selectedIconKey = "widget";
        var selectedIconLabel = new TextBlock
        {
            Text = "Ícono: Widget",
            FontSize = 11.5,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
        };

        var iconPickerGrid = new Grid { RowSpacing = 8, ColumnSpacing = 8, HorizontalAlignment = HorizontalAlignment.Left };
        for (int c = 0; c < 6; c++)
            iconPickerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        for (int r = 0; r < 2; r++)
            iconPickerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var iconButtons = new List<(string Key, string Label, Button Btn)>();
        void RefreshIconPickerVisuals()
        {
            foreach (var (key, label, btn) in iconButtons)
            {
                bool active = key == selectedIconKey;
                btn.Background = new SolidColorBrush(active
                    ? ColorHelper.FromArgb(255, 184, 245, 0)
                    : ColorHelper.FromArgb(46, 255, 255, 255));
                btn.BorderBrush = new SolidColorBrush(active
                    ? ColorHelper.FromArgb(255, 184, 245, 0)
                    : ColorHelper.FromArgb(48, 255, 255, 255));
                var strokeColor = active
                    ? ColorHelper.FromArgb(255, 13, 14, 18)
                    : ColorHelper.FromArgb(255, 188, 194, 208);
                btn.Content = CreateSolarIconElement(SolarCategoryIcons.GetPath(key), strokeColor, 18, 1.75);
                if (active) selectedIconLabel.Text = $"Ícono: {label}";
            }
        }

        for (int i = 0; i < SolarCategoryIcons.Options.Count; i++)
        {
            SolarIconOption opt = SolarCategoryIcons.Options[i];
            var iconBtn = new Button
            {
                Width = 38,
                Height = 38,
                Padding = new Thickness(0),
                Style = (Style)Application.Current.Resources["LiquidCircleButtonStyle"],
                Tag = opt.Key
            };
            ToolTipService.SetToolTip(iconBtn, opt.Label);
            iconBtn.Click += (_, _) =>
            {
                selectedIconKey = opt.Key;
                RefreshIconPickerVisuals();
            };

            Grid.SetRow(iconBtn, i / 6);
            Grid.SetColumn(iconBtn, i % 6);
            iconPickerGrid.Children.Add(iconBtn);
            iconButtons.Add((opt.Key, opt.Label, iconBtn));
        }
        RefreshIconPickerVisuals();

        var catStatusText = new TextBlock
        {
            Text = string.Empty,
            FontSize = 11.5,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 184, 245, 0)),
            Visibility = Visibility.Collapsed
        };

        var categoryListPanel = new StackPanel { Spacing = 8 };
        Button createCatBtn = CreateGlassPillButton("Crear categoría", isPrimary: true);
        createCatBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        createCatBtn.CornerRadius = new CornerRadius(16);
        createCatBtn.Padding = new Thickness(14, 9, 14, 9);
        createCatBtn.Click += async (_, _) => await CreateCategoryFromTabAsync();

        var createCatStack = new StackPanel { Spacing = 10 };
        createCatStack.Children.Add(CreateModalSectionHeader("NUEVA CATEGORÍA"));
        createCatStack.Children.Add(newCatBox);
        createCatStack.Children.Add(iconPickerGrid);
        createCatStack.Children.Add(selectedIconLabel);
        createCatStack.Children.Add(createCatBtn);
        createCatStack.Children.Add(catStatusText);

        void SyncCategoryComboItems(string? preferredId = null)
        {
            var updatedCats = ViewModel.AllCategories.Where(c => !c.IsArchived).OrderBy(c => c.Order).ToList();
            string? currentId = preferredId ?? categoryCombo.SelectedValue?.ToString();
            categoryCombo.ItemsSource = updatedCats;
            if (!string.IsNullOrEmpty(currentId) && updatedCats.Any(c => c.Id == currentId))
            {
                categoryCombo.SelectedValue = currentId;
            }
            else
            {
                categoryCombo.SelectedItem = updatedCats.FirstOrDefault();
            }
            RefreshSelectedCategoryBadge();
        }

        void RebuildManageCategoriesList()
        {
            categoryListPanel.Children.Clear();
            var cats = ViewModel.AllCategories.Where(c => !c.IsArchived).OrderBy(c => c.Order).ToList();
            if (cats.Count == 0)
            {
                categoryListPanel.Children.Add(new TextBlock
                {
                    Text = "No hay categorías activas.",
                    FontSize = 12.5,
                    Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
                });
                return;
            }

            foreach (CategoryItem cat in cats)
            {
                string currentKey = SolarCategoryIcons.ResolveIconKey(cat);
                int actCount = ViewModel.AllActiveCategoryGroups.FirstOrDefault(g => g.Id == cat.Id)?.Activities.Count ?? 0;

                var rowGrid = new Grid { ColumnSpacing = 10 };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var iconCycleBtn = new Button
                {
                    Width = 34,
                    Height = 34,
                    Padding = new Thickness(0),
                    Style = (Style)Application.Current.Resources["LiquidCircleButtonStyle"],
                    Background = new SolidColorBrush(ColorHelper.FromArgb(40, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(48, 255, 255, 255)),
                    Content = CreateSolarIconElement(SolarCategoryIcons.GetPath(currentKey), ColorHelper.FromArgb(255, 184, 245, 0), 17, 1.75)
                };
                ToolTipService.SetToolTip(iconCycleBtn, "Cambiar ícono");
                iconCycleBtn.Click += async (_, _) =>
                {
                    int curIdx = -1;
                    for (int k = 0; k < SolarCategoryIcons.Options.Count; k++)
                    {
                        if (SolarCategoryIcons.Options[k].Key == currentKey) { curIdx = k; break; }
                    }
                    SolarIconOption nextOpt = SolarCategoryIcons.Options[(curIdx + 1) % SolarCategoryIcons.Options.Count];
                    currentKey = nextOpt.Key;
                    iconCycleBtn.Content = CreateSolarIconElement(nextOpt.PathData, ColorHelper.FromArgb(255, 184, 245, 0), 17, 1.75);
                    await ViewModel.UpdateCategoryIconAsync(cat.Id, nextOpt.Key);
                    RefreshSelectedCategoryBadge();
                };

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
                infoStack.Children.Add(new TextBlock
                {
                    Text = cat.Name,
                    FontSize = 13,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 242, 244, 247)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                infoStack.Children.Add(new TextBlock
                {
                    Text = actCount == 1 ? "1 actividad" : $"{actCount} actividades",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
                });

                const string trashPath = "M4 7H20M9 7V5C9 4.45 9.45 4 10 4H14C14.55 4 15 4.45 15 5V7M6 7L7 19C7.05 19.55 7.5 20 8.05 20H15.95C16.5 20 16.95 19.55 17 19L18 7";
                bool confirmingArchive = false;
                int confirmVersion = 0;

                var archiveCatBtn = new Button
                {
                    Width = 30,
                    Height = 30,
                    Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(15),
                    Background = new SolidColorBrush(ColorHelper.FromArgb(34, 248, 113, 113)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(88, 248, 113, 113)),
                    BorderThickness = new Thickness(1),
                    Content = CreateSolarIconElement(trashPath, ColorHelper.FromArgb(255, 248, 113, 113), 14, 1.7)
                };
                ToolTipService.SetToolTip(archiveCatBtn, "Archivar categoría");

                archiveCatBtn.Click += async (_, _) =>
                {
                    if (!confirmingArchive)
                    {
                        confirmingArchive = true;
                        int version = ++confirmVersion;
                        archiveCatBtn.Width = double.NaN;
                        archiveCatBtn.Padding = new Thickness(10, 0, 10, 0);
                        archiveCatBtn.Content = new TextBlock
                        {
                            Text = "¿Archivar?",
                            FontSize = 11.5,
                            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 252, 165, 165))
                        };
                        await Task.Delay(4000);
                        if (confirmingArchive && confirmVersion == version)
                        {
                            confirmingArchive = false;
                            archiveCatBtn.Width = 30;
                            archiveCatBtn.Padding = new Thickness(0);
                            archiveCatBtn.Content = CreateSolarIconElement(trashPath, ColorHelper.FromArgb(255, 248, 113, 113), 14, 1.7);
                        }
                        return;
                    }

                    await ViewModel.SetCategoryArchivedStateAsync(cat.Id, isArchived: true);
                    SyncCategoryComboItems();
                    RebuildManageCategoriesList();
                };

                Grid.SetColumn(iconCycleBtn, 0);
                Grid.SetColumn(infoStack, 1);
                Grid.SetColumn(archiveCatBtn, 2);
                rowGrid.Children.Add(iconCycleBtn);
                rowGrid.Children.Add(infoStack);
                rowGrid.Children.Add(archiveCatBtn);

                categoryListPanel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(ColorHelper.FromArgb(62, 13, 14, 18)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(24, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 8, 10, 8),
                    Child = rowGrid
                });
            }
        }
        RebuildManageCategoriesList();

        async Task CreateCategoryFromTabAsync()
        {
            string trimmed = newCatBox.Text.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                catStatusText.Text = "Ingresá un nombre para la categoría.";
                catStatusText.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 248, 113, 113));
                catStatusText.Visibility = Visibility.Visible;
                newCatBox.Focus(FocusState.Programmatic);
                return;
            }

            await ViewModel.CreateCategoryAsync(trimmed, selectedIconKey);
            var created = ViewModel.AllCategories.Where(c => !c.IsArchived).OrderBy(c => c.Order).LastOrDefault();
            SyncCategoryComboItems(created?.Id);
            RebuildManageCategoriesList();
            newCatBox.Text = string.Empty;
            catStatusText.Text = $"Categoría \"{trimmed}\" creada ✓";
            catStatusText.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 184, 245, 0));
            catStatusText.Visibility = Visibility.Visible;
        }

        var manageCatStack = new StackPanel { Spacing = 8 };
        manageCatStack.Children.Add(CreateModalSectionHeader("TUS CATEGORÍAS"));
        manageCatStack.Children.Add(categoryListPanel);

        var categoryViewPanel = new StackPanel { Spacing = 12, UseLayoutRounding = true, Visibility = Visibility.Collapsed };
        categoryViewPanel.Children.Add(CreateModalSectionCard(createCatStack));
        categoryViewPanel.Children.Add(CreateModalSectionCard(manageCatStack));

        var rootPanel = new StackPanel { Spacing = 12, UseLayoutRounding = true };
        FrameworkElement? archiveFooterBtn = null;
        FrameworkElement? cancelFooterBtn = null;
        FrameworkElement? saveFooterBtn = null;
        FrameworkElement? doneFooterBtn = null;

        if (showModeSwitcher)
        {
            var actTabBtn = new Button
            {
                Content = "Actividad",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 32,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(0),
                FontSize = 12.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            };
            var catTabBtn = new Button
            {
                Content = "Categoría",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 32,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(0),
                FontSize = 12.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            };

            void ApplyModeVisuals()
            {
                actTabBtn.Background = new SolidColorBrush(!isCategoryMode
                    ? ColorHelper.FromArgb(255, 184, 245, 0)
                    : ColorHelper.FromArgb(0, 0, 0, 0));
                actTabBtn.Foreground = new SolidColorBrush(!isCategoryMode
                    ? ColorHelper.FromArgb(255, 13, 14, 18)
                    : ColorHelper.FromArgb(255, 165, 171, 186));

                catTabBtn.Background = new SolidColorBrush(isCategoryMode
                    ? ColorHelper.FromArgb(255, 184, 245, 0)
                    : ColorHelper.FromArgb(0, 0, 0, 0));
                catTabBtn.Foreground = new SolidColorBrush(isCategoryMode
                    ? ColorHelper.FromArgb(255, 13, 14, 18)
                    : ColorHelper.FromArgb(255, 165, 171, 186));

                activityViewPanel.Visibility = isCategoryMode ? Visibility.Collapsed : Visibility.Visible;
                categoryViewPanel.Visibility = isCategoryMode ? Visibility.Visible : Visibility.Collapsed;
                ModalTitleText.Text = isCategoryMode ? "Categorías" : "Nueva actividad";

                if (cancelFooterBtn is not null)
                    cancelFooterBtn.Visibility = isCategoryMode ? Visibility.Collapsed : Visibility.Visible;
                if (saveFooterBtn is not null)
                    saveFooterBtn.Visibility = isCategoryMode ? Visibility.Collapsed : Visibility.Visible;
                if (doneFooterBtn is not null)
                    doneFooterBtn.Visibility = isCategoryMode ? Visibility.Visible : Visibility.Collapsed;

                ModalBodyHost.UpdateLayout();
                UpdateModalScrollBlurVisibility();
            }

            actTabBtn.Click += (_, _) => { isCategoryMode = false; ApplyModeVisuals(); };
            catTabBtn.Click += (_, _) => { isCategoryMode = true; ApplyModeVisuals(); };

            var switcherGrid = new Grid { ColumnSpacing = 4 };
            switcherGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            switcherGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(actTabBtn, 0);
            Grid.SetColumn(catTabBtn, 1);
            switcherGrid.Children.Add(actTabBtn);
            switcherGrid.Children.Add(catTabBtn);

            rootPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(ColorHelper.FromArgb(92, 13, 14, 18)),
                BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(32, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                Child = switcherGrid
            });
            ApplyModeVisuals();
        }

        rootPanel.Children.Add(activityViewPanel);
        rootPanel.Children.Add(categoryViewPanel);

        bool archiveRequested = false;
        bool accepted = await ShowLiquidModalAsync(
            title: existing is null ? "Nueva actividad" : existing.Name,
            iconElement: existing is null
                ? CreatePreScaledIconElement(SolarSystemIcons.Plus18, ColorHelper.FromArgb(255, 184, 245, 0), 18, 1.8)
                : CreatePreScaledIconElement(SolarSystemIcons.Pen14, ColorHelper.FromArgb(255, 184, 245, 0), 14, 1.65),
            body: rootPanel,
            buildFooter: footer =>
            {
                if (existing is not null)
                {
                    archiveFooterBtn = CreateFloatingGlassPillButton(
                        "Archivar",
                        isPrimary: false,
                        onClick: () =>
                        {
                            archiveRequested = true;
                            CloseLiquidModal(accepted: false);
                        },
                        isDanger: true);
                    footer.Children.Add(archiveFooterBtn);
                }

                cancelFooterBtn = CreateFloatingGlassPillButton(
                    "Cancelar",
                    isPrimary: false,
                    onClick: () => CloseLiquidModal(accepted: false));
                footer.Children.Add(cancelFooterBtn);

                saveFooterBtn = CreateFloatingGlassPillButton(
                    "Guardar",
                    isPrimary: true,
                    onClick: () =>
                    {
                        if (string.IsNullOrWhiteSpace(nameBox.Text))
                        {
                            activityErrorText.Text = "Ingresá un nombre para la actividad.";
                            activityErrorText.Visibility = Visibility.Visible;
                            nameBox.Focus(FocusState.Programmatic);
                            return;
                        }
                        if (categoryCombo.SelectedValue is null)
                        {
                            activityErrorText.Text = "Creá o seleccioná una categoría primero.";
                            activityErrorText.Visibility = Visibility.Visible;
                            return;
                        }
                        CloseLiquidModal(accepted: true);
                    });
                footer.Children.Add(saveFooterBtn);

                if (showModeSwitcher)
                {
                    doneFooterBtn = CreateFloatingGlassPillButton(
                        "Listo",
                        isPrimary: true,
                        onClick: () => CloseLiquidModal(accepted: false));
                    doneFooterBtn.Visibility = Visibility.Collapsed;
                    footer.Children.Add(doneFooterBtn);
                }
            });

        if (accepted)
        {
            string selectedCatId = categoryCombo.SelectedValue?.ToString()
                ?? preselectedCategoryId
                ?? ViewModel.AllCategories.FirstOrDefault(c => !c.IsArchived)?.Id
                ?? "cat_fisica";

            await ViewModel.SaveOrUpdateActivityAsync(
                existing,
                nameBox.Text,
                selectedCatId,
                MinimalMarkdownRenderer.NormalizeLineEndings(markdownBox.Text),
                attachmentsList);
        }
        else if (archiveRequested && existing is not null)
        {
            await ViewModel.SetActivityArchivedStateAsync(existing, isArchived: true);
        }
    }

    private async void OnOpenSettingsDialogClick(object sender, RoutedEventArgs e)
    {
        string originalWallpaperPath = ViewModel.DeviceSettings.LocalWallpaperPath;

        Button pickWallpaperBtn = CreateGlassPillButton("Seleccionar wallpaper...");
        pickWallpaperBtn.HorizontalAlignment = HorizontalAlignment.Left;

        var dimmingSlider = new Slider
        {
            Header = "Oscurecimiento de fondo",
            Minimum = 10,
            Maximum = 100,
            Value = Math.Clamp(ViewModel.DeviceSettings.WallpaperDimming, 0.10, 1.00) * 100
        };

        var blurSlider = new Slider
        {
            Header = "Desenfoque de fondo",
            Minimum = 0,
            Maximum = 100,
            Value = Math.Clamp(ViewModel.DeviceSettings.WallpaperBlur, 0.0, 1.0) * 100
        };

        pickWallpaperBtn.Click += async (_, _) =>
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".webp");
            InitializeWithWindow.Initialize(picker, _hWnd);

            var file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                ViewModel.DeviceSettings.LocalWallpaperPath = file.Path;
                ApplyLocalWallpaper();
            }
        };

        dimmingSlider.ValueChanged += (_, args) =>
        {
            DimmingOverlay.Opacity = Math.Clamp(args.NewValue / 100.0, 0.10, 1.00);
        };

        blurSlider.ValueChanged += (_, args) =>
        {
            float blurPx = (float)(Math.Clamp(args.NewValue / 100.0, 0.0, 1.0) * 44.0);
            LiquidGlassSurface.UpdateWallpaperBlur(WallpaperBlurHost, blurPx);
        };

        var appearanceStack = new StackPanel { Spacing = 10 };
        appearanceStack.Children.Add(new TextBlock
        {
            Text = "FONDO Y AMBIENTE",
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            CharacterSpacing = 80,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
        });
        appearanceStack.Children.Add(pickWallpaperBtn);
        appearanceStack.Children.Add(dimmingSlider);
        appearanceStack.Children.Add(blurSlider);

        var sidebarSectionTitle = new TextBlock
        {
            Text = "CATEGORÍAS, ÍCONOS Y MENÚ LATERAL",
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            CharacterSpacing = 80,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
        };

        var sidebarCheckBoxes = new List<(string CatId, CheckBox Box)>();
        var sidebarListPanel = new StackPanel { Spacing = 6 };

        void RebuildCategoryConfigRows()
        {
            sidebarCheckBoxes.Clear();
            sidebarListPanel.Children.Clear();

            var orderedCats = ViewModel.AllCategories.Where(c => !c.IsArchived).OrderBy(c => c.Order).ToList();
            for (int i = 0; i < orderedCats.Count; i++)
            {
                CategoryItem cat = orderedCats[i];
                string currentKey = SolarCategoryIcons.ResolveIconKey(cat);

                var rowGrid = new Grid { ColumnSpacing = 8 };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var iconCycleBtn = new Button
                {
                    Width = 34,
                    Height = 34,
                    Padding = new Thickness(0),
                    Style = (Style)Application.Current.Resources["LiquidCircleButtonStyle"],
                    Background = new SolidColorBrush(ColorHelper.FromArgb(40, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(48, 255, 255, 255)),
                    Content = CreateSolarIconElement(SolarCategoryIcons.GetPath(currentKey), ColorHelper.FromArgb(255, 184, 245, 0), 18, 1.75)
                };
                ToolTipService.SetToolTip(iconCycleBtn, "Cambiar ícono");

                iconCycleBtn.Click += async (_, _) =>
                {
                    int curIdx = -1;
                    for (int k = 0; k < SolarCategoryIcons.Options.Count; k++)
                    {
                        if (SolarCategoryIcons.Options[k].Key == currentKey) { curIdx = k; break; }
                    }
                    SolarIconOption nextOpt = SolarCategoryIcons.Options[(curIdx + 1) % SolarCategoryIcons.Options.Count];
                    currentKey = nextOpt.Key;
                    iconCycleBtn.Content = CreateSolarIconElement(nextOpt.PathData, ColorHelper.FromArgb(255, 184, 245, 0), 18, 1.75);
                    await ViewModel.UpdateCategoryIconAsync(cat.Id, nextOpt.Key);
                };

                var cb = new CheckBox
                {
                    Content = new TextBlock
                    {
                        Text = cat.Name,
                        FontSize = 13,
                        Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 242, 244, 247)),
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    IsChecked = ViewModel.IsCategoryInSidebar(cat.Id),
                    MinWidth = 0,
                    VerticalAlignment = VerticalAlignment.Center
                };
                sidebarCheckBoxes.Add((cat.Id, cb));

                cb.Checked += async (_, _) =>
                {
                    var enabled = sidebarCheckBoxes.Where(x => x.Box.IsChecked == true).Select(x => x.CatId).ToList();
                    await ViewModel.UpdateSidebarCategoryIdsAsync(enabled);
                };
                cb.Unchecked += async (_, _) =>
                {
                    var enabled = sidebarCheckBoxes.Where(x => x.Box.IsChecked == true).Select(x => x.CatId).ToList();
                    await ViewModel.UpdateSidebarCategoryIdsAsync(enabled);
                };

                var upBtn = new Button
                {
                    Width = 28,
                    Height = 28,
                    Padding = new Thickness(0),
                    IsEnabled = i > 0,
                    Style = (Style)Application.Current.Resources["LiquidCircleButtonStyle"],
                    Background = new SolidColorBrush(ColorHelper.FromArgb(24, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(40, 255, 255, 255)),
                    Content = CreateSolarIconElement("M6 14.5L12 8.5L18 14.5", ColorHelper.FromArgb(255, 188, 194, 208), 14, 1.7)
                };
                upBtn.Click += async (_, _) =>
                {
                    await ViewModel.MoveCategoryOrderAsync(cat.Id, -1);
                    RebuildCategoryConfigRows();
                };

                var downBtn = new Button
                {
                    Width = 28,
                    Height = 28,
                    Padding = new Thickness(0),
                    IsEnabled = i < orderedCats.Count - 1,
                    Style = (Style)Application.Current.Resources["LiquidCircleButtonStyle"],
                    Background = new SolidColorBrush(ColorHelper.FromArgb(24, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(40, 255, 255, 255)),
                    Content = CreateSolarIconElement("M6 9.5L12 15.5L18 9.5", ColorHelper.FromArgb(255, 188, 194, 208), 14, 1.7)
                };
                downBtn.Click += async (_, _) =>
                {
                    await ViewModel.MoveCategoryOrderAsync(cat.Id, 1);
                    RebuildCategoryConfigRows();
                };

                const string trashPath = "M4 7H20M9 7V5C9 4.45 9.45 4 10 4H14C14.55 4 15 4.45 15 5V7M6 7L7 19C7.05 19.55 7.5 20 8.05 20H15.95C16.5 20 16.95 19.55 17 19L18 7";
                bool confirmingArchive = false;
                int confirmVersion = 0;

                var archiveCatBtn = new Button
                {
                    Width = 28,
                    Height = 28,
                    Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(14),
                    Background = new SolidColorBrush(ColorHelper.FromArgb(34, 248, 113, 113)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(88, 248, 113, 113)),
                    BorderThickness = new Thickness(1),
                    Content = CreateSolarIconElement(trashPath, ColorHelper.FromArgb(255, 248, 113, 113), 13.5, 1.7)
                };
                ToolTipService.SetToolTip(archiveCatBtn, "Archivar categoría");
                archiveCatBtn.Click += async (_, _) =>
                {
                    if (!confirmingArchive)
                    {
                        confirmingArchive = true;
                        int version = ++confirmVersion;
                        archiveCatBtn.Width = double.NaN;
                        archiveCatBtn.Padding = new Thickness(9, 0, 9, 0);
                        archiveCatBtn.Content = new TextBlock
                        {
                            Text = "¿Archivar?",
                            FontSize = 11,
                            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 252, 165, 165))
                        };
                        await Task.Delay(4000);
                        if (confirmingArchive && confirmVersion == version)
                        {
                            confirmingArchive = false;
                            archiveCatBtn.Width = 28;
                            archiveCatBtn.Padding = new Thickness(0);
                            archiveCatBtn.Content = CreateSolarIconElement(trashPath, ColorHelper.FromArgb(255, 248, 113, 113), 13.5, 1.7);
                        }
                        return;
                    }

                    await ViewModel.SetCategoryArchivedStateAsync(cat.Id, isArchived: true);
                    RebuildCategoryConfigRows();
                };

                Grid.SetColumn(iconCycleBtn, 0);
                Grid.SetColumn(cb, 1);
                Grid.SetColumn(upBtn, 2);
                Grid.SetColumn(downBtn, 3);
                Grid.SetColumn(archiveCatBtn, 4);
                rowGrid.Children.Add(iconCycleBtn);
                rowGrid.Children.Add(cb);
                rowGrid.Children.Add(upBtn);
                rowGrid.Children.Add(downBtn);
                rowGrid.Children.Add(archiveCatBtn);
                sidebarListPanel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(ColorHelper.FromArgb(62, 30, 33, 41)),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(24, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 7, 10, 7),
                    Child = rowGrid
                });
            }
        }

        RebuildCategoryConfigRows();

        var categoriesStack = new StackPanel { Spacing = 10 };
        categoriesStack.Children.Add(sidebarSectionTitle);
        categoriesStack.Children.Add(sidebarListPanel);

        int archivedTotal = ViewModel.ArchivedCategories.Count + ViewModel.ArchivedActivities.Count;
        var openArchivedRequested = false;
        Button openArchivedBtn = CreateGlassPillButton(archivedTotal > 0 ? $"Ver archivados ({archivedTotal})..." : "Ver elementos archivados...");
        openArchivedBtn.HorizontalAlignment = HorizontalAlignment.Left;
        openArchivedBtn.Click += (_, _) =>
        {
            openArchivedRequested = true;
            CloseLiquidModal(accepted: false);
        };

        var archivedSectionStack = new StackPanel { Spacing = 8 };
        archivedSectionStack.Children.Add(CreateModalSectionHeader("ELEMENTOS ARCHIVADOS"));
        archivedSectionStack.Children.Add(new TextBlock
        {
            Text = "Restaurá categorías o actividades archivadas, o eliminalas permanentemente.",
            FontSize = 12,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166)),
            TextWrapping = TextWrapping.Wrap
        });
        archivedSectionStack.Children.Add(openArchivedBtn);

        var accountText = new TextBlock
        {
            Text = $"{ViewModel.CurrentUserEmailDisplay} · {(ViewModel.IsCloudOnline ? ViewModel.SyncStatusText : "Offline")}",
            FontSize = 12,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
        };

        Button syncNowBtn = CreateGlassPillButton("Sincronizar ahora");
        syncNowBtn.Click += async (_, _) =>
        {
            syncNowBtn.IsEnabled = false;
            await ViewModel.ForceCloudSyncAsync();
            accountText.Text = $"{ViewModel.CurrentUserEmailDisplay} · {(ViewModel.IsCloudOnline ? ViewModel.SyncStatusText : "Offline")}";
            syncNowBtn.IsEnabled = true;
        };

        var logoutRequested = false;
        Button logoutBtn = CreateGlassPillButton("Cerrar sesión", isDanger: true);
        logoutBtn.Click += (_, _) =>
        {
            logoutRequested = true;
            CloseLiquidModal(accepted: false);
        };

        var accountStack = new StackPanel { Spacing = 10 };
        accountStack.Children.Add(new TextBlock
        {
            Text = "CUENTA Y SINCRONIZACIÓN",
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            CharacterSpacing = 80,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
        });
        accountStack.Children.Add(accountText);
        accountStack.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { syncNowBtn, logoutBtn }
        });

        var panel = new StackPanel { Spacing = 12, UseLayoutRounding = true };
        panel.Children.Add(CreateModalSectionCard(appearanceStack));
        panel.Children.Add(CreateModalSectionCard(categoriesStack));
        panel.Children.Add(CreateModalSectionCard(archivedSectionStack));
        panel.Children.Add(CreateModalSectionCard(accountStack));

        bool accepted = await ShowLiquidModalAsync(
            title: "Ajustes",
            iconElement: CreatePreScaledIconElement(
                SolarSystemIcons.Settings18,
                ColorHelper.FromArgb(255, 184, 245, 0),
                18,
                1.65),
            body: panel,
            buildFooter: footer =>
            {
                footer.Children.Add(CreateFloatingGlassPillButton(
                    "Cancelar",
                    isPrimary: false,
                    onClick: () => CloseLiquidModal(accepted: false)));
                footer.Children.Add(CreateFloatingGlassPillButton(
                    "Guardar",
                    isPrimary: true,
                    onClick: () => CloseLiquidModal(accepted: true)));
            });

        if (openArchivedRequested)
        {
            await ShowArchivedItemsDialogAsync();
            return;
        }

        if (logoutRequested)
        {
            LoginPasswordBox.Password = string.Empty;
            await ViewModel.LogoutAndResetAsync();
            return;
        }

        if (accepted)
        {
            ViewModel.DeviceSettings.WallpaperDimming = Math.Clamp(dimmingSlider.Value / 100.0, 0.10, 1.00);
            ViewModel.DeviceSettings.WallpaperBlur = Math.Clamp(blurSlider.Value / 100.0, 0.0, 1.0);
            ApplyLocalWallpaper();
            await ViewModel.CacheStore.SaveDeviceSettingsAsync(ViewModel.DeviceSettings);
        }
        else
        {
            ViewModel.DeviceSettings.LocalWallpaperPath = originalWallpaperPath;
            ApplyLocalWallpaper();
        }
    }

    private async Task ShowArchivedItemsDialogAsync()
    {
        var archivedCatsPanel = new StackPanel { Spacing = 8 };
        var archivedActsPanel = new StackPanel { Spacing = 8 };

        void RebuildArchivedLists()
        {
            archivedCatsPanel.Children.Clear();
            archivedActsPanel.Children.Clear();

            var cats = ViewModel.ArchivedCategories;
            if (cats.Count == 0)
            {
                archivedCatsPanel.Children.Add(new TextBlock
                {
                    Text = "No hay categorías archivadas.",
                    FontSize = 12.5,
                    Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
                });
            }
            else
            {
                foreach (CategoryItem cat in cats)
                {
                    archivedCatsPanel.Children.Add(BuildArchivedRow(
                        title: cat.Name,
                        subtitle: "Categoría archivada",
                        warningText: $"⚠ Se eliminará \"{cat.Name}\", sus actividades y todo su recuento e historial de la nube. No se puede deshacer.",
                        onRestore: async () =>
                        {
                            await ViewModel.SetCategoryArchivedStateAsync(cat.Id, isArchived: false);
                            RebuildArchivedLists();
                        },
                        onPermanentDelete: async () =>
                        {
                            await ViewModel.PermanentlyDeleteCategoryAsync(cat.Id);
                            RebuildArchivedLists();
                        }));
                }
            }

            var acts = ViewModel.ArchivedActivities.ToList();
            if (acts.Count == 0)
            {
                archivedActsPanel.Children.Add(new TextBlock
                {
                    Text = "No hay actividades archivadas.",
                    FontSize = 12.5,
                    Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
                });
            }
            else
            {
                var catMap = ViewModel.AllCategories.ToDictionary(c => c.Id, c => c.Name);
                foreach (ActivityItem act in acts)
                {
                    string catName = catMap.TryGetValue(act.CategoryId, out string? n) ? n : "Sin categoría";
                    archivedActsPanel.Children.Add(BuildArchivedRow(
                        title: act.Name,
                        subtitle: catName,
                        warningText: $"⚠ Se eliminará \"{act.Name}\" y todo su recuento e historial de la nube. No se puede deshacer.",
                        onRestore: async () =>
                        {
                            await ViewModel.SetActivityArchivedStateAsync(act, isArchived: false);
                            RebuildArchivedLists();
                        },
                        onPermanentDelete: async () =>
                        {
                            await ViewModel.PermanentlyDeleteActivityAsync(act.Id);
                            RebuildArchivedLists();
                        }));
                }
            }

            ModalBodyHost.UpdateLayout();
            UpdateModalScrollBlurVisibility();
        }

        Border BuildArchivedRow(
            string title,
            string subtitle,
            string warningText,
            Func<Task> onRestore,
            Func<Task> onPermanentDelete)
        {
            var container = new StackPanel { Spacing = 8 };

            var mainRow = new Grid { ColumnSpacing = 8 };
            mainRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mainRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mainRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            textStack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 242, 244, 247)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            textStack.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontSize = 11,
                Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
            });

            Button restoreBtn = CreateGlassPillButton("Restaurar", isPrimary: true);
            restoreBtn.Padding = new Thickness(10, 5, 10, 5);
            restoreBtn.FontSize = 11.5;

            Button deleteBtn = CreateGlassPillButton("Eliminar", isDanger: true);
            deleteBtn.Padding = new Thickness(10, 5, 10, 5);
            deleteBtn.FontSize = 11.5;

            Grid.SetColumn(textStack, 0);
            Grid.SetColumn(restoreBtn, 1);
            Grid.SetColumn(deleteBtn, 2);
            mainRow.Children.Add(textStack);
            mainRow.Children.Add(restoreBtn);
            mainRow.Children.Add(deleteBtn);

            var confirmPanel = new Border
            {
                Visibility = Visibility.Collapsed,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(ColorHelper.FromArgb(36, 239, 68, 68)),
                BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(88, 239, 68, 68)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8)
            };
            var confirmStack = new StackPanel { Spacing = 8 };
            confirmStack.Children.Add(new TextBlock
            {
                Text = warningText,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 254, 202, 202)),
                TextWrapping = TextWrapping.Wrap
            });
            Button cancelConfirmBtn = CreateGlassPillButton("Cancelar");
            cancelConfirmBtn.Padding = new Thickness(10, 4, 10, 4);
            cancelConfirmBtn.FontSize = 11.5;
            Button confirmDeleteBtn = CreateGlassPillButton("Borrar todo", isDanger: true);
            confirmDeleteBtn.Padding = new Thickness(10, 4, 10, 4);
            confirmDeleteBtn.FontSize = 11.5;

            confirmStack.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Children = { cancelConfirmBtn, confirmDeleteBtn }
            });
            confirmPanel.Child = confirmStack;

            restoreBtn.Click += async (_, _) =>
            {
                restoreBtn.IsEnabled = false;
                await onRestore();
            };
            deleteBtn.Click += (_, _) =>
            {
                confirmPanel.Visibility = Visibility.Visible;
                ModalBodyHost.UpdateLayout();
                UpdateModalScrollBlurVisibility();
            };
            cancelConfirmBtn.Click += (_, _) =>
            {
                confirmPanel.Visibility = Visibility.Collapsed;
                ModalBodyHost.UpdateLayout();
                UpdateModalScrollBlurVisibility();
            };
            confirmDeleteBtn.Click += async (_, _) =>
            {
                confirmDeleteBtn.IsEnabled = false;
                await onPermanentDelete();
            };

            container.Children.Add(mainRow);
            container.Children.Add(confirmPanel);

            return new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(ColorHelper.FromArgb(62, 13, 14, 18)),
                BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(24, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 8, 11, 8),
                Child = container
            };
        }

        RebuildArchivedLists();

        var catsCardStack = new StackPanel { Spacing = 8 };
        catsCardStack.Children.Add(CreateModalSectionHeader("CATEGORÍAS ARCHIVADAS"));
        catsCardStack.Children.Add(archivedCatsPanel);

        var actsCardStack = new StackPanel { Spacing = 8 };
        actsCardStack.Children.Add(CreateModalSectionHeader("ACTIVIDADES ARCHIVADAS"));
        actsCardStack.Children.Add(archivedActsPanel);

        var rootPanel = new StackPanel { Spacing = 12, UseLayoutRounding = true };
        rootPanel.Children.Add(CreateModalSectionCard(catsCardStack));
        rootPanel.Children.Add(CreateModalSectionCard(actsCardStack));

        await ShowLiquidModalAsync(
            title: "Elementos archivados",
            iconElement: CreatePreScaledIconElement(SolarSystemIcons.Widget18, ColorHelper.FromArgb(255, 184, 245, 0), 17, 1.7),
            body: rootPanel,
            buildFooter: footer =>
            {
                footer.Children.Add(CreateFloatingGlassPillButton(
                    "Cerrar",
                    isPrimary: true,
                    onClick: () => CloseLiquidModal(accepted: false)));
            });
    }

    private Task<bool> ShowLiquidModalAsync(
        string title,
        FrameworkElement iconElement,
        FrameworkElement body,
        Action<StackPanel> buildFooter)
    {
        _activeModalTcs?.TrySetResult(false);
        var tcs = new TaskCompletionSource<bool>();
        _activeModalTcs = tcs;

        ModalTitleText.Text = title;
        ModalHeaderIconHost.Content = iconElement;
        ModalBodyHost.Content = body;
        ModalFooterPanel.Children.Clear();
        buildFooter(ModalFooterPanel);

        LiquidModalOverlay.Visibility = Visibility.Visible;
        LiquidModalOverlay.UpdateLayout();
        UpdateModalScrollBlurVisibility();
        ModalBodyScrollViewer.ChangeView(0, 0, 1, disableAnimation: true);
        LiquidModalCloseBtn.Focus(FocusState.Programmatic);

        return tcs.Task;
    }

    private void CloseLiquidModal(bool accepted)
    {
        if (LiquidModalOverlay.Visibility == Visibility.Visible)
        {
            LiquidModalOverlay.Visibility = Visibility.Collapsed;
            ModalBodyHost.Content = null;
            ModalFooterPanel.Children.Clear();
        }

        TaskCompletionSource<bool>? tcs = _activeModalTcs;
        _activeModalTcs = null;
        tcs?.TrySetResult(accepted);
    }

    private void OnModalBodyScrollMetricsChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateModalScrollBlurVisibility();
    }

    private void UpdateModalScrollBlurVisibility()
    {
        Visibility edgeVis = ModalBodyScrollViewer.ScrollableHeight > 1.0
            ? Visibility.Visible
            : Visibility.Collapsed;
        ModalTopEdgeBlurHost.Visibility = edgeVis;
    }

    private static Grid CreateFloatingGlassPillButton(string text, bool isPrimary, Action onClick, bool isDanger = false)
    {
        var wrapper = new Grid { UseLayoutRounding = false };
        var glassHost = new Grid { IsHitTestVisible = false };
        LiquidGlassSurface.AttachModalActionPillGlass(glassHost, cornerRadius: 12.0f);

        var btn = new Button
        {
            Content = text,
            Style = (Style)Application.Current.Resources["LiquidGlassPillButtonStyle"]
        };

        if (isPrimary)
        {
            btn.Background = (Brush)Application.Current.Resources["LiquidGlassPrimaryFillGradientBrush"];
            btn.BorderBrush = (Brush)Application.Current.Resources["LiquidGlassPrimarySpecularRimBrush"];
            btn.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 184, 245, 0));
        }
        else if (isDanger)
        {
            btn.Background = (Brush)Application.Current.Resources["LiquidGlassDangerFillGradientBrush"];
            btn.BorderBrush = (Brush)Application.Current.Resources["LiquidGlassDangerSpecularRimBrush"];
            btn.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 248, 113, 113));
        }
        else
        {
            btn.Background = (Brush)Application.Current.Resources["LiquidGlassNeutralFillGradientBrush"];
            btn.BorderBrush = (Brush)Application.Current.Resources["LiquidGlassCapsuleSpecularRimBrush"];
        }

        btn.Click += (_, _) => onClick();
        wrapper.Children.Add(glassHost);
        wrapper.Children.Add(btn);
        return wrapper;
    }

    private static TextBlock CreateModalSectionHeader(string text)
        => new()
        {
            Text = text,
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            CharacterSpacing = 80,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
        };

    private static TextBox CreateDarkGlassTextBox(string placeholder, string initialText = "", bool multiline = false)
    {
        var box = new TextBox
        {
            RequestedTheme = ElementTheme.Dark,
            PlaceholderText = placeholder,
            FontSize = 13.5,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(ColorHelper.FromArgb(88, 13, 14, 18)),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(34, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 242, 244, 247)),
            PlaceholderForeground = new SolidColorBrush(ColorHelper.FromArgb(255, 136, 142, 156)),
            VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center,
            Padding = new Thickness(12, 9, 12, 9)
        };
        if (multiline)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.Height = 230;
            box.VerticalContentAlignment = VerticalAlignment.Top;
            ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        }
        // WinUI 3 trunca el texto en el primer salto de línea si se asigna Text antes de AcceptsReturn = true.
        box.Text = initialText;
        return box;
    }

    private void OnLiquidModalCloseClick(object sender, RoutedEventArgs e)
    {
        CloseLiquidModal(accepted: false);
    }

    private void OnLiquidModalBackdropPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, LiquidModalOverlay))
        {
            e.Handled = true;
            CloseLiquidModal(accepted: false);
        }
    }

    private void OnLiquidModalKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            CloseLiquidModal(accepted: false);
        }
    }

    private static Border CreateModalSectionCard(UIElement child)
        => new()
        {
            CornerRadius = new CornerRadius(16),
            Background = new SolidColorBrush(ColorHelper.FromArgb(66, 30, 33, 41)),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(26, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 12, 14, 12),
            Child = child
        };

    private static Button CreateGlassPillButton(string text, bool isPrimary = false, bool isDanger = false)
    {
        var btn = new Button
        {
            Content = text,
            Style = (Style)Application.Current.Resources["LiquidGlassPillButtonStyle"]
        };

        if (isPrimary)
        {
            btn.Background = new SolidColorBrush(ColorHelper.FromArgb(44, 184, 245, 0));
            btn.BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(115, 184, 245, 0));
            btn.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 184, 245, 0));
        }
        else if (isDanger)
        {
            btn.Background = new SolidColorBrush(ColorHelper.FromArgb(34, 239, 68, 68));
            btn.BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(90, 239, 68, 68));
            btn.Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 248, 113, 113));
        }

        return btn;
    }

    private static FrameworkElement CreatePreScaledIconElement(
        string scaledPathData,
        global::Windows.UI.Color strokeColor,
        double boxSize = 18,
        double strokeThickness = 1.65)
        => new Microsoft.UI.Xaml.Shapes.Path
        {
            Width = boxSize,
            Height = boxSize,
            Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), scaledPathData),
            Stroke = new SolidColorBrush(strokeColor),
            StrokeThickness = strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.None,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding = true
        };

    private static FrameworkElement CreateSolarIconElement(
        string pathData,
        global::Windows.UI.Color strokeColor,
        double boxSize = 18,
        double strokeThickness = 1.75)
    {
        string scaledData = SolarCategoryIcons.ScalePathData(pathData, boxSize);
        var path = new Microsoft.UI.Xaml.Shapes.Path
        {
            Width = boxSize,
            Height = boxSize,
            Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), scaledData),
            Stroke = new SolidColorBrush(strokeColor),
            StrokeThickness = strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.None,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding = true
        };
        return path;
    }

    private delegate IntPtr SubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam,
        nuint uIdSubclass,
        nuint dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        nuint uIdSubclass,
        nuint dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        nuint uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(
        IntPtr hInst,
        string lpszName,
        uint uType,
        int cxDesired,
        int cyDesired,
        uint fuLoad);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(
        IntPtr hWnd,
        uint Msg,
        IntPtr wParam,
        IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attr,
        ref int attrValue,
        int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(
        IntPtr hwnd,
        int attr,
        out int attrValue,
        int attrSize);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern int FillRect(IntPtr hDC, ref RECT lprc, IntPtr hbr);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(uint crColor);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }
}
