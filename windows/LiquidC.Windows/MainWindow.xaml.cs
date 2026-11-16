using LiquidC.Windows.Core.Models;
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
        // 1. Extender el contenido hacia la barra de título nativa de Windows 11
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBarDragRegion);

        // 2. Activar DesktopAcrylicBackdrop real de Windows 11 si está soportado
        if (DesktopAcrylicController.IsSupported())
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }

        // 3. Tamaño inicial de escritorio
        ResizeWindow(width: 960, height: 840);
    }

    private async Task InitializeViewModelAndWallpaperAsync()
    {
        await ViewModel.InitializeAsync();
        ApplyLocalWallpaper();

        if (ViewModel.DeviceSettings.IsCompactMode)
        {
            ResizeWindow(width: 430, height: 780);
        }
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

    private async void OnGridCellClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GridCellViewModel cell } || cell.IsFuture)
        {
            return;
        }

        ViewModel.SelectGridDate(cell.Date);

        // Si el usuario toca un día anterior a Ayer, mostrar resumen en modo solo lectura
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

    private async void OnToggleCompactModeClick(object sender, RoutedEventArgs e)
    {
        ViewModel.DeviceSettings.IsCompactMode = !ViewModel.DeviceSettings.IsCompactMode;
        if (ViewModel.DeviceSettings.IsCompactMode)
        {
            ResizeWindow(width: 430, height: 780);
        }
        else
        {
            ResizeWindow(width: 960, height: 840);
        }

        await ViewModel.CacheStore.SaveDeviceSettingsAsync(ViewModel.DeviceSettings);
    }

    /// <summary>
    /// Abre la vista 100% de SOLO LECTURA para visualizar el contenido Markdown y los adjuntos en Storage,
    /// impidiendo ediciones accidentales durante el entrenamiento o estudio.
    /// </summary>
    private async void OnOpenReadOnlyMarkdownClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ActivityItem activity })
        {
            return;
        }

        var panel = new StackPanel { Spacing = 14, MaxWidth = 620 };

        var mdViewer = new ScrollViewer
        {
            MaxHeight = 420,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(activity.MarkdownContent)
                    ? "(Sin notas en Markdown)"
                    : activity.MarkdownContent,
                IsTextSelectionEnabled = true,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 14,
                LineHeight = 22
            }
        };
        panel.Children.Add(mdViewer);

        if (activity.Attachments.Count > 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "Archivos Adjuntos (Firebase Storage):",
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            });

            foreach (AttachmentItem att in activity.Attachments)
            {
                var linkBtn = new HyperlinkButton
                {
                    Content = $"📎 {att.Name} ({att.Type.ToUpperInvariant()})",
                    NavigateUri = Uri.TryCreate(att.Url, UriKind.Absolute, out var uri) ? uri : null
                };
                panel.Children.Add(linkBtn);
            }
        }

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = $"{activity.Name} · Solo Lectura",
            Content = panel,
            CloseButtonText = "Cerrar",
            RequestedTheme = ElementTheme.Dark
        };

        await dialog.ShowAsync();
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

    private async void OnRestoreArchivedActivityClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ActivityItem archived })
        {
            await ViewModel.SetActivityArchivedStateAsync(archived, isArchived: false);
        }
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
                attachmentsStatus.Text = "Iniciá sesión en Firebase primero desde 'Fondo / Cloud'.";
                return;
            }

            attachmentsStatus.Text = "Subiendo archivo a Storage...";
            var (uploaded, error) = await ViewModel.StorageService.UploadAttachmentAsync(
                ViewModel.DeviceSettings.FirebaseStorageBucket,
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
        var projectIdBox = new TextBox
        {
            Header = "Firebase Project ID",
            PlaceholderText = "ej. liquidc-personal-2026",
            Text = ViewModel.DeviceSettings.FirebaseProjectId
        };

        var apiKeyBox = new TextBox
        {
            Header = "Firebase Web API Key",
            PlaceholderText = "AIzaSy...",
            Text = ViewModel.DeviceSettings.FirebaseApiKey
        };

        var bucketBox = new TextBox
        {
            Header = "Firebase Storage Bucket",
            PlaceholderText = "ej. liquidc-personal-2026.firebasestorage.app",
            Text = ViewModel.DeviceSettings.FirebaseStorageBucket
        };

        var emailBox = new TextBox
        {
            Header = "Email personal (Firebase Auth)",
            Text = ViewModel.DeviceSettings.UserEmail
        };

        var passwordBox = new PasswordBox
        {
            Header = "Contraseña (solo necesaria para iniciar sesión por primera vez)"
        };

        var pickWallpaperBtn = new Button
        {
            Content = "Elegir Wallpaper Horizontal Local (PC - 0 ms)..."
        };

        var wallpaperLabel = new TextBlock
        {
            Text = string.IsNullOrEmpty(ViewModel.DeviceSettings.LocalWallpaperPath)
                ? "Usando wallpaper oscuro predeterminado"
                : ViewModel.DeviceSettings.LocalWallpaperPath,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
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

        var panel = new StackPanel { Spacing = 10, MinWidth = 440 };
        panel.Children.Add(pickWallpaperBtn);
        panel.Children.Add(wallpaperLabel);
        panel.Children.Add(projectIdBox);
        panel.Children.Add(apiKeyBox);
        panel.Children.Add(bucketBox);
        panel.Children.Add(emailBox);
        panel.Children.Add(passwordBox);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "Wallpaper Local & Sincronización Firebase",
            Content = panel,
            PrimaryButtonText = "Guardar y Sincronizar",
            CloseButtonText = "Cerrar",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = ElementTheme.Dark
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.DeviceSettings.FirebaseProjectId = projectIdBox.Text.Trim();
            ViewModel.DeviceSettings.FirebaseApiKey = apiKeyBox.Text.Trim();
            ViewModel.DeviceSettings.FirebaseStorageBucket = string.IsNullOrWhiteSpace(bucketBox.Text)
                ? $"{projectIdBox.Text.Trim()}.firebasestorage.app"
                : bucketBox.Text.Trim();

            if (!string.IsNullOrWhiteSpace(emailBox.Text) && !string.IsNullOrWhiteSpace(passwordBox.Password))
            {
                await ViewModel.AuthService.SignInWithEmailPasswordAsync(
                    ViewModel.DeviceSettings.FirebaseApiKey,
                    emailBox.Text.Trim(),
                    passwordBox.Password,
                    ViewModel.DeviceSettings,
                    ViewModel.CacheStore);
            }

            await ViewModel.CacheStore.SaveDeviceSettingsAsync(ViewModel.DeviceSettings);
            await ViewModel.ReconnectFirebaseAsync();
        }
    }
}
