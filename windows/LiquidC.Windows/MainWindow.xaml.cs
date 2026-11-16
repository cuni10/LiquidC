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
    public DashboardViewModel ViewModel { get; }

    public MainWindow()
    {
        this.InitializeComponent();

        ViewModel = new DashboardViewModel(DispatcherQueue);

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

        ResizeWindow(width: 1260, height: 800);
    }

    private async Task InitializeViewModelAndWallpaperAsync()
    {
        await ViewModel.InitializeAsync();
        ApplyLocalWallpaper();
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

    private void ResizeWindow(int width, int height)
    {
        IntPtr hWnd = WindowNative.GetWindowHandle(this);
        WindowId windowId = Win32Interop.GetWindowIdFromWindow(hWnd);
        AppWindow appWindow = AppWindow.GetFromWindowId(windowId);
        appWindow.Resize(new SizeInt32(width, height));

        // Tope de tamaño mínimo de ventana para preservar la estética horizontal de 3 columnas
        appWindow.Changed += (s, args) =>
        {
            if (args.DidSizeChange)
            {
                int minW = 1140;
                int minH = 680;
                if (s.Size.Width < minW || s.Size.Height < minH)
                {
                    s.Resize(new SizeInt32(Math.Max(s.Size.Width, minW), Math.Max(s.Size.Height, minH)));
                }
            }
        };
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
                    btn.Content = "✓";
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
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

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
            Content = "Seleccionar imagen..."
        };

        var dimmingSlider = new Slider
        {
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
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

            var file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                ViewModel.DeviceSettings.LocalWallpaperPath = file.Path;
                ApplyLocalWallpaper();
            }
        };

        var panel = new StackPanel { Spacing = 12, MinWidth = 340 };
        panel.Children.Add(pickWallpaperBtn);
        panel.Children.Add(dimmingSlider);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Wallpaper",
            Content = panel,
            PrimaryButtonText = "OK",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = ElementTheme.Dark
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.DeviceSettings.WallpaperDimming = dimmingSlider.Value / 100.0;
            ApplyLocalWallpaper();
            await ViewModel.CacheStore.SaveDeviceSettingsAsync(ViewModel.DeviceSettings);
        }
    }
}
