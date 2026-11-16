using System.Runtime.InteropServices;
using LiquidC.Windows.Core.Models;
using LiquidC.Windows.Core.Services;
using LiquidC.Windows.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace LiquidC.Windows;

public sealed partial class MainWindow : Window
{
    private const int WM_GETMINMAXINFO = 0x0024;
    private const nuint MinSizeSubclassId = 101;
    private const double MinWindowDipWidth = 920.0;
    private const double MinWindowDipHeight = 600.0;
    private const double DefaultWindowDipWidth = 1240.0;
    private const double DefaultWindowDipHeight = 780.0;

    private IntPtr _hWnd;
    private SubclassProc? _subclassDelegate;

    public DashboardViewModel ViewModel { get; }

    public MainWindow()
    {
        this.InitializeComponent();

        ViewModel = new DashboardViewModel(DispatcherQueue);
        ViewModel.BentoLayoutInvalidated += OnBentoLayoutInvalidated;

        ConfigureWindowAndBackdrop();
        _ = InitializeViewModelAndWallpaperAsync();
    }

    private void ConfigureWindowAndBackdrop()
    {
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBarDragRegion);

        if (DesktopAcrylicController.IsSupported())
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }

        _hWnd = WindowNative.GetWindowHandle(this);
        InstallMinMaxWindowSubclass(_hWnd);
        ApplyInitialDpiAwareWindowSize(_hWnd);

        this.Closed += (_, _) => DetachMinMaxWindowSubclass();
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
        await ViewModel.InitializeAsync();
        ApplyLocalWallpaper();
        ApplyResponsiveBentoLayout(BentoScrollViewer.ViewportWidth);
        ViewModel.UpdateActivityGridSizing(ActivityGridViewport.ActualWidth);
    }

    private void ApplyLocalWallpaper()
    {
        DimmingOverlay.Opacity = Math.Clamp(ViewModel.DeviceSettings.WallpaperDimming, 0.45, 0.95);

        string customPath = ViewModel.DeviceSettings.LocalWallpaperPath;
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
        {
            WallpaperImage.Source = new BitmapImage(new Uri(customPath));
            return;
        }

        string defaultPath = Path.Combine(AppContext.BaseDirectory, "Assets", "default_pc_dark.png");
        if (File.Exists(defaultPath))
        {
            WallpaperImage.Source = new BitmapImage(new Uri(defaultPath));
        }
    }

    private void OnBentoLayoutInvalidated()
    {
        ApplyResponsiveBentoLayout(BentoScrollViewer.ViewportWidth);
        ViewModel.UpdateActivityGridSizing(ActivityGridViewport.ActualWidth);
    }

    private void OnBentoViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyResponsiveBentoLayout(e.NewSize.Width);
    }

    private void OnActivityGridViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ViewModel.UpdateActivityGridSizing(e.NewSize.Width);
    }

    private void ApplyResponsiveBentoLayout(double availableWidth)
    {
        if (availableWidth <= 0) return;

        bool hasCol2 = ViewModel.HasColumn2;
        bool hasCol3 = ViewModel.HasColumn3;

        var activeElements = new List<FrameworkElement> { BentoCol0 };
        if (hasCol2) activeElements.Add(BentoCol1);
        if (hasCol3) activeElements.Add(BentoCol2);

        int colCount;
        if (activeElements.Count == 1)
        {
            colCount = 1;
        }
        else if (activeElements.Count == 2)
        {
            colCount = availableWidth >= 520 ? 2 : 1;
        }
        else
        {
            colCount = availableWidth >= 740 ? 3 : (availableWidth >= 500 ? 2 : 1);
        }

        if (colCount == 1 && activeElements.Count == 1 && availableWidth > 480)
        {
            BentoColDef0.Width = new GridLength(460);
        }
        else
        {
            BentoColDef0.Width = new GridLength(1, GridUnitType.Star);
        }

        BentoColDef1.Width = colCount >= 2 ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        BentoColDef2.Width = colCount >= 3 ? new GridLength(1, GridUnitType.Star) : new GridLength(0);

        if (colCount == 3)
        {
            Grid.SetColumn(BentoCol0, 0);
            Grid.SetRow(BentoCol0, 0);

            Grid.SetColumn(BentoCol1, 1);
            Grid.SetRow(BentoCol1, 0);

            Grid.SetColumn(BentoCol2, 2);
            Grid.SetRow(BentoCol2, 0);
        }
        else if (colCount == 2)
        {
            Grid.SetColumn(activeElements[0], 0);
            Grid.SetRow(activeElements[0], 0);

            Grid.SetColumn(activeElements[1], 1);
            Grid.SetRow(activeElements[1], 0);

            if (activeElements.Count == 3)
            {
                Grid.SetColumn(activeElements[2], 1);
                Grid.SetRow(activeElements[2], 1);
            }
        }
        else
        {
            for (int i = 0; i < activeElements.Count; i++)
            {
                Grid.SetColumn(activeElements[i], 0);
                Grid.SetRow(activeElements[i], i);
            }
        }
    }

    private async void OnLoginSubmitClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.LoginWithEmailPasswordAsync(LoginEmailBox.Text, LoginPasswordBox.Password);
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

    private void OnClearCategoryFilterClick(object sender, RoutedEventArgs e)
        => ViewModel.ToggleCategoryFilter(null);

    private void OnCategoryHeaderFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string categoryId })
        {
            ViewModel.ToggleCategoryFilter(categoryId);
        }
    }

    private async void OnForceSyncClick(object sender, RoutedEventArgs e)
        => await ViewModel.ForceCloudSyncAsync();

    private void OnOpenReadOnlyMarkdownClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ActivityItem activity })
        {
            ViewModel.OpenReadOnlyInspector(activity);
        }
    }

    private void OnCloseInspectorClick(object sender, RoutedEventArgs e)
        => ViewModel.CloseReadOnlyInspector();

    private async void OnGridCellClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GridCellViewModel cell } || cell.IsFuture)
        {
            return;
        }

        ViewModel.SelectGridDate(cell.Date);

        if (!cell.IsEditable)
        {
            string summary = ViewModel.SelectedDayReadOnlySummary.Count == 0
                ? "—"
                : "• " + string.Join("\n• ", ViewModel.SelectedDayReadOnlySummary);

            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = cell.Date.ToString("dd MMM yyyy"),
                Content = new TextBlock
                {
                    Text = summary,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 14
                },
                CloseButtonText = "Cerrar",
                RequestedTheme = ElementTheme.Dark
            };
            await dialog.ShowAsync();
        }
    }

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

    private async void OnShowArchivedDialogClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 380 };
        if (ViewModel.ArchivedActivities.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "—",
                Foreground = new SolidColorBrush(Colors.Gray)
            });
        }
        else
        {
            foreach (ActivityItem item in ViewModel.ArchivedActivities.ToList())
            {
                var row = new Grid { Padding = new Thickness(8, 6, 8, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var txt = new TextBlock { Text = item.Name, VerticalAlignment = VerticalAlignment.Center };
                var btn = new Button { Content = "Reactivar", CornerRadius = new CornerRadius(6) };
                btn.Click += async (_, _) =>
                {
                    await ViewModel.SetActivityArchivedStateAsync(item, isArchived: false);
                    btn.IsEnabled = false;
                    btn.Content = "OK";
                };

                Grid.SetColumn(txt, 0);
                Grid.SetColumn(btn, 1);
                row.Children.Add(txt);
                row.Children.Add(btn);
                panel.Children.Add(row);
            }
        }

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Archivadas",
            Content = panel,
            CloseButtonText = "Cerrar",
            RequestedTheme = ElementTheme.Dark
        };
        await dialog.ShowAsync();
    }

    private async Task ShowActivityEditorDialogAsync(ActivityItem? existing, string? preselectedCategoryId)
    {
        var nameBox = new TextBox
        {
            PlaceholderText = "Nombre",
            Text = existing?.Name ?? string.Empty
        };

        var categoryCombo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = ViewModel.AllCategories.Where(c => !c.IsArchived).ToList(),
            DisplayMemberPath = "Name",
            SelectedValuePath = "Id",
            SelectedValue = existing?.CategoryId ?? preselectedCategoryId ?? ViewModel.AllCategories.FirstOrDefault()?.Id
        };

        var newCatPanel = new Grid { ColumnSpacing = 8 };
        newCatPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        newCatPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var newCatBox = new TextBox { PlaceholderText = "Nueva categoría..." };
        var newCatBtn = new Button { Content = "+" };
        Grid.SetColumn(newCatBox, 0);
        Grid.SetColumn(newCatBtn, 1);
        newCatPanel.Children.Add(newCatBox);
        newCatPanel.Children.Add(newCatBtn);

        newCatBtn.Click += async (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(newCatBox.Text))
            {
                await ViewModel.CreateCategoryAsync(newCatBox.Text);
                categoryCombo.ItemsSource = ViewModel.AllCategories.Where(c => !c.IsArchived).ToList();
                categoryCombo.SelectedItem = ViewModel.AllCategories.LastOrDefault();
                newCatBox.Text = string.Empty;
            }
        };

        var markdownBox = new TextBox
        {
            PlaceholderText = "Markdown...",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 180,
            Text = existing?.MarkdownContent ?? string.Empty
        };

        var attachmentsList = existing?.Attachments.ToList() ?? [];
        var attachmentsStatus = new TextBlock
        {
            Text = attachmentsList.Count > 0 ? $"{attachmentsList.Count} adjuntos" : "",
            FontSize = 11
        };

        var uploadBtn = new Button
        {
            Content = "Adjuntar archivo (Storage)..."
        };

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

            attachmentsStatus.Text = "...";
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
            }
            else
            {
                attachmentsStatus.Text = error ?? "Error";
            }
        };

        var rootPanel = new StackPanel { Spacing = 10, MinWidth = 420 };
        rootPanel.Children.Add(nameBox);
        rootPanel.Children.Add(categoryCombo);
        rootPanel.Children.Add(newCatPanel);
        rootPanel.Children.Add(markdownBox);
        rootPanel.Children.Add(uploadBtn);
        rootPanel.Children.Add(attachmentsStatus);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = existing is null ? "Nueva" : existing.Name,
            Content = rootPanel,
            PrimaryButtonText = "Guardar",
            SecondaryButtonText = existing is not null ? "Archivar" : string.Empty,
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = ElementTheme.Dark
        };

        ContentDialogResult result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(nameBox.Text))
        {
            string selectedCatId = categoryCombo.SelectedValue?.ToString()
                ?? preselectedCategoryId
                ?? ViewModel.AllCategories.FirstOrDefault()?.Id
                ?? "cat_fisica";

            await ViewModel.SaveOrUpdateActivityAsync(
                existing,
                nameBox.Text,
                selectedCatId,
                markdownBox.Text,
                attachmentsList);
        }
        else if (result == ContentDialogResult.Secondary && existing is not null)
        {
            await ViewModel.SetActivityArchivedStateAsync(existing, isArchived: true);
        }
    }

    private async void OnOpenSettingsDialogClick(object sender, RoutedEventArgs e)
    {
        var pickWallpaperBtn = new Button
        {
            Content = "Seleccionar wallpaper..."
        };

        var dimmingSlider = new Slider
        {
            Header = "Oscurecimiento de fondo",
            Minimum = 45,
            Maximum = 95,
            Value = ViewModel.DeviceSettings.WallpaperDimming * 100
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
            DimmingOverlay.Opacity = Math.Clamp(args.NewValue / 100.0, 0.45, 0.95);
        };

        var syncNowBtn = new Button
        {
            Content = "Sincronizar ahora"
        };
        syncNowBtn.Click += async (_, _) =>
        {
            syncNowBtn.IsEnabled = false;
            await ViewModel.ForceCloudSyncAsync();
            syncNowBtn.IsEnabled = true;
        };

        var accountText = new TextBlock
        {
            Text = $"{ViewModel.CurrentUserEmailDisplay} · {(ViewModel.IsCloudOnline ? "Online" : "Offline")}",
            FontSize = 12,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
        };

        var logoutRequested = false;
        var logoutBtn = new Button
        {
            Content = "Cerrar sesión",
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 239, 68, 68))
        };

        var panel = new StackPanel { Spacing = 14, MinWidth = 340 };
        panel.Children.Add(pickWallpaperBtn);
        panel.Children.Add(dimmingSlider);
        panel.Children.Add(new Border
        {
            Height = 1,
            Background = new SolidColorBrush(ColorHelper.FromArgb(255, 35, 38, 47))
        });
        panel.Children.Add(accountText);
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { syncNowBtn, logoutBtn }
        });

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Ajustes",
            Content = panel,
            PrimaryButtonText = "OK",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = ElementTheme.Dark
        };

        logoutBtn.Click += (_, _) =>
        {
            logoutRequested = true;
            dialog.Hide();
        };

        ContentDialogResult result = await dialog.ShowAsync();
        if (logoutRequested)
        {
            LoginPasswordBox.Password = string.Empty;
            await ViewModel.LogoutAndResetAsync();
            return;
        }

        if (result == ContentDialogResult.Primary)
        {
            ViewModel.DeviceSettings.WallpaperDimming = dimmingSlider.Value / 100.0;
            ApplyLocalWallpaper();
            await ViewModel.CacheStore.SaveDeviceSettingsAsync(ViewModel.DeviceSettings);
        }
        else
        {
            ApplyLocalWallpaper();
        }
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
