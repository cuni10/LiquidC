using System.Globalization;
using System.Runtime.InteropServices;
using LiquidC.Windows.Core.Models;
using LiquidC.Windows.Core.Services;
using LiquidC.Windows.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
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

        _hWnd = WindowNative.GetWindowHandle(this);
        InstallMinMaxWindowSubclass(_hWnd);
        ApplyInitialDpiAwareWindowSize(_hWnd);

        this.Activated += async (_, args) =>
        {
            if (args.WindowActivationState != WindowActivationState.Deactivated && ViewModel.IsLoggedIn)
            {
                await ViewModel.OnWindowActivatedAsync();
            }
        };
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
        ApplyCategoriesContainerLayout();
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
        ApplyCategoriesContainerLayout();
    }

    private void ApplyCategoriesContainerLayout()
    {
        if (ViewModel.ActiveCategoryGroups.Count == 1)
        {
            CategoriesRepeater.MaxWidth = 460;
            CategoriesRepeater.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            CategoriesRepeater.MaxWidth = double.PositiveInfinity;
            CategoriesRepeater.HorizontalAlignment = HorizontalAlignment.Stretch;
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

        var activeCategories = ViewModel.AllCategories.Where(c => !c.IsArchived).ToList();
        string initialCatId = existing?.CategoryId ?? preselectedCategoryId ?? activeCategories.FirstOrDefault()?.Id ?? "cat_fisica";

        var categoryCombo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = activeCategories,
            DisplayMemberPath = "Name",
            SelectedValuePath = "Id",
            SelectedValue = initialCatId
        };

        var applyIconBtn = new Button
        {
            Content = "Aplicar ícono",
            VerticalAlignment = VerticalAlignment.Center
        };

        var catSelectRow = new Grid { ColumnSpacing = 8 };
        catSelectRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        catSelectRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(categoryCombo, 0);
        Grid.SetColumn(applyIconBtn, 1);
        catSelectRow.Children.Add(categoryCombo);
        catSelectRow.Children.Add(applyIconBtn);

        var newCatPanel = new Grid { ColumnSpacing = 8 };
        newCatPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        newCatPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var newCatBox = new TextBox { PlaceholderText = "Nueva categoría..." };
        var newCatBtn = new Button { Content = "+" };
        Grid.SetColumn(newCatBox, 0);
        Grid.SetColumn(newCatBtn, 1);
        newCatPanel.Children.Add(newCatBox);
        newCatPanel.Children.Add(newCatBtn);

        // Selector de íconos Solar (aplica al cambiar ícono de la categoría seleccionada o al crear una nueva)
        CategoryItem? currentCatObj = activeCategories.FirstOrDefault(c => c.Id == initialCatId);
        string selectedIconKey = currentCatObj is not null ? SolarCategoryIcons.ResolveIconKey(currentCatObj) : "widget";
        var iconPickerGrid = new Grid { RowSpacing = 8, ColumnSpacing = 8 };
        for (int c = 0; c < 6; c++)
            iconPickerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
        for (int r = 0; r < 2; r++)
            iconPickerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var iconButtons = new List<(string Key, Button Btn)>();

        void RefreshIconPickerVisuals()
        {
            foreach (var (key, btn) in iconButtons)
            {
                bool active = key == selectedIconKey;
                btn.Background = new SolidColorBrush(active
                    ? ColorHelper.FromArgb(255, 184, 245, 0)
                    : ColorHelper.FromArgb(255, 30, 33, 41));
                btn.BorderBrush = new SolidColorBrush(active
                    ? ColorHelper.FromArgb(255, 184, 245, 0)
                    : ColorHelper.FromArgb(80, 255, 255, 255));
                var strokeColor = active
                    ? ColorHelper.FromArgb(255, 13, 14, 18)
                    : ColorHelper.FromArgb(255, 148, 153, 166);
                btn.Content = CreateSolarIconElement(SolarCategoryIcons.GetPath(key), strokeColor, 16, 1.85);
            }
        }

        for (int i = 0; i < SolarCategoryIcons.Options.Count; i++)
        {
            SolarIconOption opt = SolarCategoryIcons.Options[i];
            var iconBtn = new Button
            {
                Width = 36,
                Height = 36,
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
            iconButtons.Add((opt.Key, iconBtn));
        }

        RefreshIconPickerVisuals();

        categoryCombo.SelectionChanged += (_, _) =>
        {
            if (categoryCombo.SelectedItem is CategoryItem chosenCat)
            {
                selectedIconKey = SolarCategoryIcons.ResolveIconKey(chosenCat);
                RefreshIconPickerVisuals();
            }
        };

        applyIconBtn.Click += async (_, _) =>
        {
            if (categoryCombo.SelectedValue is string catId)
            {
                await ViewModel.UpdateCategoryIconAsync(catId, selectedIconKey);
                applyIconBtn.Content = "Aplicado ✓";
            }
        };

        newCatBtn.Click += async (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(newCatBox.Text))
            {
                await ViewModel.CreateCategoryAsync(newCatBox.Text, selectedIconKey);
                var updatedCats = ViewModel.AllCategories.Where(c => !c.IsArchived).ToList();
                categoryCombo.ItemsSource = updatedCats;
                categoryCombo.SelectedItem = updatedCats.LastOrDefault();
                newCatBox.Text = string.Empty;
            }
        };

        var markdownBox = new TextBox
        {
            PlaceholderText = "Markdown...",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 160,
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
        rootPanel.Children.Add(catSelectRow);
        rootPanel.Children.Add(iconPickerGrid);
        rootPanel.Children.Add(newCatPanel);
        rootPanel.Children.Add(markdownBox);
        rootPanel.Children.Add(uploadBtn);
        rootPanel.Children.Add(attachmentsStatus);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = existing is null ? "Nueva" : existing.Name,
            Content = new ScrollViewer
            {
                Content = rootPanel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 540
            },
            PrimaryButtonText = "Guardar",
            SecondaryButtonText = existing is not null ? "Archivar" : string.Empty,
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = ElementTheme.Dark
        };

        ContentDialogResult result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            string selectedCatId = categoryCombo.SelectedValue?.ToString()
                ?? preselectedCategoryId
                ?? ViewModel.AllCategories.FirstOrDefault()?.Id
                ?? "cat_fisica";

            await ViewModel.UpdateCategoryIconAsync(selectedCatId, selectedIconKey);

            if (!string.IsNullOrWhiteSpace(nameBox.Text))
            {
                await ViewModel.SaveOrUpdateActivityAsync(
                    existing,
                    nameBox.Text,
                    selectedCatId,
                    markdownBox.Text,
                    attachmentsList);
            }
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

        // Configuración de categorías visibles en el menú lateral
        var sidebarSectionTitle = new TextBlock
        {
            Text = "MENÚ LATERAL",
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            CharacterSpacing = 80,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 148, 153, 166))
        };

        var sidebarCheckBoxes = new List<(string CatId, CheckBox Box)>();
        var sidebarListPanel = new StackPanel { Spacing = 4 };

        foreach (CategoryItem cat in ViewModel.AllCategories.Where(c => !c.IsArchived).OrderBy(c => c.Order))
        {
            string iconPath = SolarCategoryIcons.GetPath(SolarCategoryIcons.ResolveIconKey(cat));
            var contentRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children =
                {
                    CreateSolarIconElement(iconPath, ColorHelper.FromArgb(255, 184, 245, 0), 15, 1.75),
                    new TextBlock
                    {
                        Text = cat.Name,
                        FontSize = 13,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
            };

            var cb = new CheckBox
            {
                Content = contentRow,
                IsChecked = ViewModel.IsCategoryInSidebar(cat.Id),
                MinWidth = 0
            };

            sidebarCheckBoxes.Add((cat.Id, cb));
            sidebarListPanel.Children.Add(cb);
        }

        async Task PersistSidebarSelectionAsync()
        {
            List<string> enabled = sidebarCheckBoxes
                .Where(x => x.Box.IsChecked == true)
                .Select(x => x.CatId)
                .ToList();
            await ViewModel.UpdateSidebarCategoryIdsAsync(enabled);
        }

        foreach (var (_, cb) in sidebarCheckBoxes)
        {
            cb.Checked += async (_, _) => await PersistSidebarSelectionAsync();
            cb.Unchecked += async (_, _) => await PersistSidebarSelectionAsync();
        }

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

        var panel = new StackPanel { Spacing = 14, MinWidth = 360 };
        panel.Children.Add(pickWallpaperBtn);
        panel.Children.Add(dimmingSlider);
        panel.Children.Add(new Border
        {
            Height = 1,
            Background = new SolidColorBrush(ColorHelper.FromArgb(255, 35, 38, 47))
        });
        panel.Children.Add(sidebarSectionTitle);
        panel.Children.Add(sidebarListPanel);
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
            Content = new ScrollViewer
            {
                Content = panel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 520
            },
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

    private static FrameworkElement CreateSolarIconElement(
        string pathData,
        global::Windows.UI.Color strokeColor,
        double boxSize = 16,
        double strokeThickness = 1.75)
    {
        string hex = $"#{strokeColor.A:X2}{strokeColor.R:X2}{strokeColor.G:X2}{strokeColor.B:X2}";
        string widthStr = boxSize.ToString(CultureInfo.InvariantCulture);
        string thickStr = strokeThickness.ToString(CultureInfo.InvariantCulture);
        string escapedData = System.Security.SecurityElement.Escape(pathData) ?? pathData;

        string xaml =
            "<Viewbox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
            $"Width='{widthStr}' Height='{widthStr}' UseLayoutRounding='False'>" +
            "<Canvas Width='24' Height='24' UseLayoutRounding='False'>" +
            $"<Path Data='{escapedData}' Stroke='{hex}' StrokeThickness='{thickStr}' " +
            "StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' />" +
            "</Canvas></Viewbox>";

        return (FrameworkElement)XamlReader.Load(xaml);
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
