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

        // Proporción horizontal widescreen estilo Obsidian en Windows 11
        ResizeWindow(width: 1280, height: 780);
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
                ? "Sin actividades registradas en esta fecha."
                : "• " + string.Join("\n• ", ViewModel.SelectedDayReadOnlySummary);

            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = $"Historial · {cell.Date:dd MMM yyyy} (Solo lectura)",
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
        => await ShowActivityEditorDialogAsync(existing: null);

    private async void OnEditActivityClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ActivityItem activity })
        {
            await ShowActivityEditorDialogAsync(existing: activity);
        }
    }

    private async void OnShowArchivedDialogClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 420 };
        if (ViewModel.ArchivedActivities.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "No hay actividades archivadas en este momento.",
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
                    btn.Content = "Reactivada";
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
            Title = "Actividades Archivadas (Historial intacto)",
            Content = panel,
            CloseButtonText = "Cerrar",
            RequestedTheme = ElementTheme.Dark
        };
        await dialog.ShowAsync();
    }

    private async Task ShowActivityEditorDialogAsync(ActivityItem? existing)
    {
        var nameBox = new TextBox
        {
            Header = "Nombre de la actividad",
            PlaceholderText = "Ej. Salir a correr, Inglés, Rust...",
            Text = existing?.Name ?? string.Empty
        };

        var categoryCombo = new ComboBox
        {
            Header = "Categoría",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = ViewModel.AllCategories.Where(c => !c.IsArchived).ToList(),
            DisplayMemberPath = "Name",
            SelectedValuePath = "Id",
            SelectedValue = existing?.CategoryId ?? ViewModel.AllCategories.FirstOrDefault()?.Id
        };

        var newCatPanel = new Grid { ColumnSpacing = 8 };
        newCatPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        newCatPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var newCatBox = new TextBox { PlaceholderText = "O crear nueva categoría..." };
        var newCatBtn = new Button { Content = "Crear Categoría" };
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
            Header = "Contenido / Rutina en Markdown (Opcional)",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 190,
            Text = existing?.MarkdownContent ?? string.Empty
        };

        var attachmentsList = existing?.Attachments.ToList() ?? [];
        var attachmentsStatus = new TextBlock
        {
            Text = $"Adjuntos actuales: {attachmentsList.Count}",
            FontSize = 12
        };

        var uploadBtn = new Button
        {
            Content = "Subir PDF / Imagen a Firebase Storage..."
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
                attachmentsStatus.Text = "Reconectando a Firebase Auth...";
                return;
            }

            attachmentsStatus.Text = "Subiendo archivo a Storage...";
            var (uploaded, error) = await ViewModel.StorageService.UploadAttachmentAsync(
                FirebaseAuthRestService.DefaultStorageBucket,
                ViewModel.AuthService.CurrentUid,
                token,
                existing?.Id ?? "draft",
                file.Path);

            if (uploaded is not null)
            {
                attachmentsList.Add(uploaded);
                attachmentsStatus.Text = $"Subido: {uploaded.Name} (Total: {attachmentsList.Count})";
            }
            else
            {
                attachmentsStatus.Text = error ?? "Error al subir adjunto.";
            }
        };

        var rootPanel = new StackPanel { Spacing = 12, MinWidth = 460 };
        rootPanel.Children.Add(nameBox);
        rootPanel.Children.Add(categoryCombo);
        rootPanel.Children.Add(newCatPanel);
        rootPanel.Children.Add(markdownBox);
        rootPanel.Children.Add(uploadBtn);
        rootPanel.Children.Add(attachmentsStatus);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = existing is null ? "Nueva Actividad" : $"Editar: {existing.Name}",
            Content = rootPanel,
            PrimaryButtonText = "Guardar",
            SecondaryButtonText = existing is not null ? "Archivar (Soft Delete)" : string.Empty,
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = ElementTheme.Dark
        };

        ContentDialogResult result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(nameBox.Text))
        {
            string selectedCatId = categoryCombo.SelectedValue?.ToString()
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
            Content = "Elegir Wallpaper Horizontal Local (PC · 0 ms)..."
        };

        var wallpaperLabel = new TextBlock
        {
            Text = string.IsNullOrEmpty(ViewModel.DeviceSettings.LocalWallpaperPath)
                ? "Usando wallpaper oscuro predeterminado"
                : ViewModel.DeviceSettings.LocalWallpaperPath,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };

        var dimmingSlider = new Slider
        {
            Header = "Oscurecimiento del Fondo (Dimming)",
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
                wallpaperLabel.Text = file.Path;
                ApplyLocalWallpaper();
            }
        };

        var syncInfo = new TextBlock
        {
            Text = $"Estado Cloud: {ViewModel.SyncStatusText}\nDetalle: {ViewModel.SyncDetailText}",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };

        var panel = new StackPanel { Spacing = 12, MinWidth = 420 };
        panel.Children.Add(pickWallpaperBtn);
        panel.Children.Add(wallpaperLabel);
        panel.Children.Add(dimmingSlider);
        panel.Children.Add(syncInfo);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Fondo Wallpaper & Estado de Sincronización",
            Content = panel,
            PrimaryButtonText = "Guardar",
            CloseButtonText = "Cerrar",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = ElementTheme.Dark
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.DeviceSettings.WallpaperDimming = dimmingSlider.Value / 100.0;
            ApplyLocalWallpaper();
            await ViewModel.CacheStore.SaveDeviceSettingsAsync(ViewModel.DeviceSettings);
            await ViewModel.ForceCloudSyncAsync();
        }
    }
}
