using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Clippo.Models;
using Clippo.Services;

namespace Clippo;

public partial class MainWindow : Window
{
    private readonly App app;
    private string filter = "All";
    private ClipboardEntry? selected;
    private bool updating;
    private bool editing;
    private bool busy;
    private bool ready;
    private bool previewReady;
    private readonly DispatcherTimer searchTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private CancellationTokenSource? gifSearchCancellation;

    public MainWindow(App app)
    {
        this.app = app;
        InitializeComponent();
        searchTimer.Tick += (_, _) =>
        {
            searchTimer.Stop();
            if (filter == "Gif") _ = SearchGifsAsync();
            else if (filter is "Emoji" or "Symbol") RefreshPicker();
            else RefreshHistory();
        };
        ready = true;
        RefreshFolders();
        RefreshStatus();
    }

    public void Open(bool settings)
    {
        CloseImagePreview();
        if (settings) ShowSettings();
        else
        {
            HistoryView.Visibility = Visibility.Visible;
            SettingsView.Visibility = Visibility.Collapsed;
            EditView.Visibility = Visibility.Collapsed;
            SetSearchExpanded(false);
            SwitchMode();
            if (filter is not ("Emoji" or "Symbol" or "Gif")) HistoryList.Focus();
            if (app.PasteTarget == IntPtr.Zero) ShowStatus("Haz clic para copiar");
        }
    }

    public void RefreshHistory()
    {
        if (!ready || filter is "Emoji" or "Symbol" or "Gif") return;
        var id = selected?.Id;
        var folder = FolderFilter.SelectedItem as string;
        var entries = app.State.Entries.Where(entry =>
            (filter == "All" || filter == "Favorites" && entry.IsFavorite || entry.Kind.ToString() == filter)
            && (string.IsNullOrEmpty(folder) || folder == "Todas las carpetas" || entry.Folder == folder)
            && ClipboardStore.Matches(entry, SearchBox.Text)).ToList();
        updating = true;
        HistoryList.ItemsSource = entries;
        HistoryList.SelectedItem = entries.FirstOrDefault(e => e.Id == id) ?? entries.FirstOrDefault();
        updating = false;
        var next = HistoryList.SelectedItem as ClipboardEntry;
        if (!previewReady || !ReferenceEquals(selected, next)) SetSelected(next);
        else UpdatePasteLabel();
        EmptyView.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var hasFilters = !string.IsNullOrWhiteSpace(SearchBox.Text) || filter != "All" || folder is not null && folder != "Todas las carpetas";
        EmptyTitle.Text = hasFilters ? "Sin resultados" : "El portapapeles está vacío";
        EmptyDescription.Text = hasFilters ? "Prueba con otra búsqueda o cambia el filtro." : "Copia texto, enlaces o imágenes\npara verlos aquí.";
        CountLabel.Text = $"Recientes ({entries.Count})";
        RefreshStatus();
    }

    private void RefreshFolders()
    {
        updating = true;
        var active = FolderFilter.SelectedItem as string;
        FolderFilter.ItemsSource = new[] { "Todas las carpetas" }.Concat(app.State.Folders).ToList();
        FolderFilter.SelectedItem = active != null && FolderFilter.Items.Contains(active) ? active : "Todas las carpetas";
        EntryFolder.ItemsSource = new[] { "Sin carpeta" }.Concat(app.State.Folders).ToList();
        updating = false;
    }

    private void SetSelected(ClipboardEntry? entry)
    {
        previewReady = true;
        selected = entry;
        editing = true;
        Editor.Text = entry?.Text ?? "";
        TitleEditor.Text = entry?.Title ?? "";
        TitleEditor.Visibility = entry?.Kind == ClipKind.Image ? Visibility.Visible : Visibility.Collapsed;
        TagBox.Text = entry == null ? "" : string.Join(", ", entry.Tags);
        EntryFolder.Text = string.IsNullOrEmpty(entry?.Folder) ? "Sin carpeta" : entry.Folder;
        PreviewMeta.Text = entry == null ? "Selecciona algo de tu historial" : entry.KindLabel + " · " + (entry.SourceApp.Length > 0 ? entry.SourceApp + " · " : "") + entry.TimeLabel;
        var image = entry?.Kind == ClipKind.Image;
        Editor.Visibility = image ? Visibility.Collapsed : Visibility.Visible;
        ImagePreview.Visibility = image ? Visibility.Visible : Visibility.Collapsed;
        ImagePreview.Source = null;
        if (image && EditView.Visibility == Visibility.Visible && entry != null) LoadImagePreview(entry);
        PreviewHint.Visibility = entry == null ? Visibility.Visible : Visibility.Collapsed;
        Editor.IsEnabled = entry != null;
        TagBox.IsEnabled = EntryFolder.IsEnabled = PasteButton.IsEnabled = DeleteButton.IsEnabled = CopyButton.IsEnabled = entry != null;
        PlainButton.IsEnabled = TransformButton.IsEnabled = entry != null && !image;
        UpdatePasteLabel();
        editing = false;
    }

    private void LoadImagePreview(ClipboardEntry entry)
    {
        if (entry.ImageBytes is not { Length: > 0 }) return;
        try
        {
            using var stream = new MemoryStream(entry.ImageBytes, false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 520; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
            ImagePreview.Source = bitmap;
        }
        catch (Exception) { ShowStatus("No se pudo mostrar esta imagen."); }
    }

    private void UpdatePasteLabel()
    {
        var grid = PasteButton.Content as Grid;
        if (grid?.Children[0] is TextBlock label) label.Text = app.PasteTarget == IntPtr.Zero ? "Copiar selección" : "Pegar selección";
        PlainButton.Content = app.PasteTarget == IntPtr.Zero ? "Copiar sin formato" : "Pegar sin formato";
    }

    public void RefreshStatus()
    {
        if (!ready) return;
        StatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, app.State.Settings.CaptureEnabled ? "Accent" : "Muted");
        StatusLabel.Text = app.IsDemo ? "Demostración · Sin captura" : !app.CanSave ? "Historial no disponible" : app.State.Settings.CaptureEnabled ? "Captura activa" : "Captura pausada";
        PauseButton.Content = new SymbolIcon { Kind = app.State.Settings.CaptureEnabled ? "Pause" : "Play" };
        PauseButton.ToolTip = app.State.Settings.CaptureEnabled ? "Pausar captura" : "Reanudar captura";
        ShortcutLabel.Text = app.State.Settings.ShortcutEnabled ?
            app.State.Settings.Shortcut.Replace("+", " + ") : "Bandeja";
    }

    public void ShowStatus(string message) { if (ready) StatusLabel.Text = message; }

    private void SetSearchExpanded(bool expanded)
    {
        SearchRow.Height = new GridLength(expanded ? 31 : 0);
        SearchBar.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        if (expanded)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
        else
        {
            if (SearchBox.Text.Length > 0) SearchBox.Clear();
            HistoryList.Focus();
        }
    }

    private void SearchToggle_Click(object sender, RoutedEventArgs e)
    {
        bool expanded = SearchBar.Visibility == Visibility.Visible && HistoryView.Visibility == Visibility.Visible;
        if (HistoryView.Visibility != Visibility.Visible) Open(false);
        SetSearchExpanded(!expanded);
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        searchTimer.Stop();
        if (filter == "Gif") gifSearchCancellation?.Cancel();
        searchTimer.Start();
    }
    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton button) filter = button.Tag as string ?? "All";
        if (!ready) return;
        SetSearchExpanded(false);
        SwitchMode();
    }

    private void SwitchMode()
    {
        bool picker = filter is "Emoji" or "Symbol";
        bool gifs = filter == "Gif";
        HistoryHeader.Visibility = HistoryContent.Visibility = picker || gifs ? Visibility.Collapsed : Visibility.Visible;
        PickerView.Visibility = picker ? Visibility.Visible : Visibility.Collapsed;
        GifView.Visibility = gifs ? Visibility.Visible : Visibility.Collapsed;
        gifSearchCancellation?.Cancel();
        SearchPlaceholder.Text = gifs ? "Buscar GIF en Wikimedia Commons" : picker ?
            "Buscar emojis o símbolos" : "Buscar en el historial";
        SearchButton.ToolTip = SearchPlaceholder.Text;
        if (picker)
        {
            updating = true;
            var items = filter == "Emoji" ? PickerCatalog.Emojis : PickerCatalog.Symbols;
            PickerCategory.ItemsSource = PickerCatalog.Groups(items);
            PickerCategory.SelectedIndex = 0;
            updating = false;
            PickerSource.Text = filter == "Emoji" ? "Unicode Emoji 18.0 · CLDR 49" : "Símbolos · Unicode CLDR 49";
            RefreshPicker();
        }
        else if (gifs)
        {
            GifList.ItemsSource = null;
            GifStatus.Text = "Pulsa la lupa para buscar GIF";
        }
        else RefreshHistory();
    }

    private void PickerCategory_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (ready && !updating) RefreshPicker();
    }

    private void RefreshPicker()
    {
        if (filter is not ("Emoji" or "Symbol")) return;
        var items = filter == "Emoji" ? PickerCatalog.Emojis : PickerCatalog.Symbols;
        PickerList.ItemsSource = PickerCatalog.Rows(items, PickerCategory.SelectedItem as string, SearchBox.Text);
    }

    private async void PickerItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PickerItem item }) return;
        var entry = new ClipboardEntry { Kind = ClipKind.Text, Text = item.Glyph };
        if (app.PasteTarget == IntPtr.Zero)
        {
            ShowStatus(await PasteService.CopyAsync(entry) ? "Copiado para pegar." : "No se pudo copiar.");
        }
        else
        {
            var target = app.PasteTarget;
            app.HidePanel();
            if (!await PasteService.PasteAsync(entry, target))
            {
                app.ShowPanel(target);
                ShowStatus(await PasteService.CopyAsync(entry) ? "No se pudo pegar; quedó copiado." : "No se pudo copiar ni pegar.");
            }
        }
        e.Handled = true;
    }

    private async Task SearchGifsAsync()
    {
        if (filter != "Gif") return;
        string query = SearchBox.Text.Trim();
        gifSearchCancellation?.Cancel();
        GifList.ItemsSource = null;
        if (query.Length == 0) { GifStatus.Text = "Pulsa la lupa para buscar GIF"; return; }
        var cancellation = new CancellationTokenSource();
        gifSearchCancellation = cancellation;
        GifStatus.Text = "Buscando GIF…";
        try
        {
            var results = await WikimediaGifService.SearchAsync(query, cancellation.Token);
            if (cancellation.IsCancellationRequested || filter != "Gif" || SearchBox.Text.Trim() != query) return;
            GifList.ItemsSource = results;
            GifStatus.Text = results.Count == 0 ? "No se encontraron GIF" : $"GIF encontrados: {results.Count}";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.Text.Json.JsonException or IOException or InvalidOperationException)
        {
            if (!cancellation.IsCancellationRequested) GifStatus.Text = "No se pudo buscar. Comprueba tu conexión.";
        }
        finally
        {
            if (ReferenceEquals(gifSearchCancellation, cancellation)) gifSearchCancellation = null;
            cancellation.Dispose();
        }
    }

    private async void UseGif_Click(object sender, RoutedEventArgs e)
    {
        if (busy || sender is not Button { Tag: GifResult gif }) return;
        busy = true;
        GifStatus.Text = "Descargando GIF…";
        try
        {
            string file = await WikimediaGifService.DownloadAsync(gif, CancellationToken.None);
            if (!await PasteService.CopyFileAsync(file, gif.MediaUrl)) throw new IOException("No se pudo copiar el GIF.");
            GifStatus.Text = "GIF animado listo para pegar";
            if (app.PasteTarget != IntPtr.Zero)
            {
                var target = app.PasteTarget;
                app.HidePanel();
                if (!await PasteService.PasteCurrentAsync(target))
                {
                    app.ShowPanel(target);
                    ShowStatus("El GIF está copiado. Pégalo manualmente en la aplicación de destino.");
                }
            }
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or InvalidDataException or TaskCanceledException)
        {
            var link = new ClipboardEntry { Kind = ClipKind.Link, Text = gif.MediaUrl };
            if (app.PasteTarget == IntPtr.Zero)
            {
                GifStatus.Text = await PasteService.CopyAsync(link) ? "No se pudo descargar; enlace GIF copiado" : "No se pudo usar el GIF";
            }
            else
            {
                var target = app.PasteTarget;
                app.HidePanel();
                if (!await PasteService.PasteAsync(link, target))
                {
                    app.ShowPanel(target);
                    GifStatus.Text = "No se pudo descargar ni pegar el GIF";
                }
            }
        }
        finally { busy = false; }
        e.Handled = true;
    }

    private void OpenGifSource_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GifResult gif }) return;
        try { Process.Start(new ProcessStartInfo { FileName = gif.PageUrl, UseShellExecute = true }); }
        catch { GifStatus.Text = "No se pudo abrir la página de origen."; }
        e.Handled = true;
    }

    public void OnPanelHidden()
    {
        CloseImagePreview();
        gifSearchCancellation?.Cancel();
        searchTimer.Stop();
    }
    private void FolderFilter_Changed(object sender, SelectionChangedEventArgs e) { if (ready && !updating) RefreshHistory(); }
    private void History_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!updating) SetSelected(HistoryList.SelectedItem as ClipboardEntry); }
    private void Editor_Changed(object sender, TextChangedEventArgs e) { if (ready && !editing && selected != null) ShowStatus("Edición en vista previa · Guarda los cambios o pega para aplicarlos."); }

    private void CardFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ClipboardEntry entry })
        {
            entry.IsFavorite = !entry.IsFavorite;
            app.SaveSoon();
            RefreshHistory();
            e.Handled = true;
        }
    }

    private ClipboardEntry? ApplyEdits()
    {
        if (selected == null) return null;
        bool changed = false;
        if (selected.Kind == ClipKind.Image && selected.Title != TitleEditor.Text.Trim())
        {
            selected.Title = TitleEditor.Text.Trim();
            changed = true;
        }
        if (selected.Kind != ClipKind.Image && selected.Text != Editor.Text)
        {
            selected.Text = Editor.Text;
            selected.Title = "";
            selected.Html = selected.Rtf = "";
            selected.Kind = Uri.TryCreate(selected.Text.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https") ? ClipKind.Link : ClipKind.Text;
            selected.ContentHash = ClipboardMonitor.ComputeHash(selected);
            changed = true;
        }
        var folder = EntryFolder.Text.Trim();
        if (folder.Length > 60) folder = folder[..60];
        folder = folder == "Sin carpeta" ? "" : folder;
        if (selected.Folder != folder) { selected.Folder = folder; changed = true; }
        if (selected.Folder.Length > 0 && !app.State.Folders.Contains(selected.Folder))
        {
            app.State.Folders.Add(selected.Folder);
            RefreshFolders();
            EntryFolder.Text = selected.Folder;
            changed = true;
        }
        var tags = TagBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(t => t.TrimStart('#')).Where(t => t.Length > 0).Select(t => t.Length > 40 ? t[..40] : t).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
        if (!selected.Tags.SequenceEqual(tags)) { selected.Tags = tags; changed = true; }
        if (changed) app.SaveSoon();
        return selected;
    }

    private void SaveEntry_Click(object sender, RoutedEventArgs e) { if (ApplyEdits() != null) { Open(false); ShowStatus("Cambios guardados."); } }
    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (selected == null) return;
        var entry = selected;
        if (MessageBox.Show(this, "¿Eliminar este elemento del historial?", "Eliminar elemento", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        app.State.Entries.Remove(entry);
        app.SaveSoon();
        RefreshHistory();
    }

    private async Task Paste(bool plain)
    {
        if (busy) return;
        var entry = ApplyEdits();
        if (entry == null) return;
        busy = true;
        try
        {
            if (app.PasteTarget == IntPtr.Zero)
            {
                var copied = await PasteService.CopyAsync(entry, plain);
                ShowStatus(copied ? "Copiado. Ya puedes pegarlo donde quieras." : "No se pudo copiar. Inténtalo de nuevo.");
                return;
            }
            var target = app.PasteTarget;
            app.HidePanel();
            if (!await PasteService.PasteAsync(entry, target, plain))
            {
                app.ShowPanel(target);
                var copied = await PasteService.CopyAsync(entry, plain);
                ShowStatus(copied ? "No se pudo pegar en esa ventana. El contenido está copiado para pegarlo manualmente." : "No se pudo copiar ni pegar. Inténtalo de nuevo.");
            }
        }
        finally { busy = false; }
    }
    private async void Paste_Click(object sender, RoutedEventArgs e) => await Paste(false);
    private async void PlainPaste_Click(object sender, RoutedEventArgs e) => await Paste(true);
    private async void History_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindParent<ListBoxItem>(source) != null && FindParent<Button>(source) == null) await Paste(false);
    }
    private void PreviewImage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ClipboardEntry entry } ||
            entry.Kind != ClipKind.Image || entry.ImageBytes is not { Length: > 0 }) return;
        try
        {
            using var stream = new MemoryStream(entry.ImageBytes, false);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 2400;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            var area = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
            var dpi = VisualTreeHelper.GetDpi(this);
            LargeImage.Width = Math.Min(1120, Math.Max(220, area.Width / dpi.DpiScaleX - 70));
            LargeImage.Height = Math.Min(780, Math.Max(160, area.Height / dpi.DpiScaleY - 95));
            LargeImage.Source = bitmap;
            LargeImageTitle.Text = entry.DisplayTitle;
            LargeImagePopup.IsOpen = true;
        }
        catch (Exception) { ShowStatus("No se pudo ampliar esta imagen."); }
        e.Handled = true;
    }

    private void SaveImage_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button { DataContext: ClipboardEntry entry } ||
            entry.Kind != ClipKind.Image || entry.ImageBytes is not { Length: > 0 } bytes) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Guardar imagen",
            Filter = "Imagen PNG (*.png)|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            FileName = "Clippo-" + entry.CreatedAt.ToLocalTime().ToString("yyyyMMdd-HHmmss") + ".png"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllBytes(dialog.FileName, bytes);
            ShowStatus("Imagen guardada como PNG.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            MessageBox.Show(this, "No se pudo guardar la imagen: " + ex.Message, "Clippo", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public void CloseImagePreview() => LargeImagePopup.IsOpen = false;
    private void CloseImagePreview_Click(object sender, RoutedEventArgs e) => CloseImagePreview();
    private void LargeImagePopup_Closed(object sender, EventArgs e) => LargeImage.Source = null;

    private void CardMore_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.ContextMenu != null)
        {
            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.IsOpen = true;
            e.Handled = true;
        }
    }
    private async void CardMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: ClipboardEntry entry } item) return;
        HistoryList.SelectedItem = entry;
        SetSelected(entry);
        switch (item.Tag as string)
        {
            case "edit":
                HistoryView.Visibility = SettingsView.Visibility = Visibility.Collapsed;
                EditView.Visibility = Visibility.Visible;
                if (entry.Kind == ClipKind.Image) LoadImagePreview(entry);
                else Editor.Focus();
                break;
            case "plain": if (entry.Kind != ClipKind.Image) await Paste(true); break;
            case "copy": Copy_Click(sender, e); break;
            case "favorite": entry.IsFavorite = !entry.IsFavorite; app.SaveSoon(); RefreshHistory(); break;
            case "delete": Delete_Click(sender, e); break;
        }
    }
    private static T? FindParent<T>(DependencyObject? source) where T : DependencyObject
    {
        while (source != null)
        {
            if (source is T result) return result;
            source = source is System.Windows.Media.Visual || source is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        }
        return null;
    }
    private void Transform_Click(object sender, RoutedEventArgs e) { TransformButton.ContextMenu.PlacementTarget = TransformButton; TransformButton.ContextMenu.IsOpen = true; }
    private void TransformItem_Click(object sender, RoutedEventArgs e)
    {
        if (selected == null || selected.Kind == ClipKind.Image || sender is not MenuItem item) return;
        Editor.Text = (item.Tag as string) switch
        {
            "upper" => Editor.Text.ToUpperInvariant(), "lower" => Editor.Text.ToLowerInvariant(),
            "spaces" => Regex.Replace(Editor.Text.Trim(), @"[^\S\r\n]+", " "),
            "line" => Regex.Replace(Editor.Text, @"\s+", " ").Trim(), _ => Editor.Text
        };
    }
    private async void Copy_Click(object sender, RoutedEventArgs e)
    {
        var entry = ApplyEdits();
        if (entry != null) ShowStatus(await PasteService.CopyAsync(entry) ? "Copiado al portapapeles." : "No se pudo copiar.");
    }

    private void ShowSettings()
    {
        updating = true;
        try { StartupCheck.IsChecked = !app.IsDemo && StartupService.IsEnabled(); }
        catch (Exception ex) { StartupCheck.IsChecked = false; ShowStatus("No se pudo consultar el inicio: " + ex.Message); }
        ShortcutCheck.IsChecked = app.State.Settings.ShortcutEnabled;
        ShortcutCombo.IsEnabled = app.State.Settings.ShortcutEnabled;
        foreach (ComboBoxItem item in ShortcutCombo.Items)
            item.IsSelected = item.Tag?.ToString() == app.State.Settings.Shortcut;
        CaptureCheck.IsChecked = app.State.Settings.CaptureEnabled;
        CaptureCheck.IsEnabled = app.CanSave;
        StartupCheck.IsEnabled = !app.IsDemo;
        foreach (ComboBoxItem item in LimitCombo.Items) item.IsSelected = item.Tag?.ToString() == app.State.Settings.MaxHistory.ToString();
        foreach (ComboBoxItem item in DaysCombo.Items) item.IsSelected = item.Tag?.ToString() == app.State.Settings.RetentionDays.ToString();
        updating = false;
        HistoryView.Visibility = Visibility.Collapsed;
        EditView.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Visible;
    }
    private void Settings_Click(object sender, RoutedEventArgs e) => ShowSettings();
    private void Back_Click(object sender, RoutedEventArgs e) => Open(false);
    private void Setting_Changed(object sender, RoutedEventArgs e)
    {
        if (!ready || updating) return;
        if (sender == StartupCheck && !app.IsDemo)
        {
            try { StartupService.SetEnabled(StartupCheck.IsChecked == true); app.State.Settings.StartWithWindows = StartupCheck.IsChecked == true; }
            catch (Exception ex) { updating = true; StartupCheck.IsChecked = app.State.Settings.StartWithWindows; updating = false; ShowStatus("No se pudo cambiar el inicio: " + ex.Message); return; }
        }
        app.State.Settings.ShortcutEnabled = ShortcutCheck.IsChecked == true;
        ShortcutCombo.IsEnabled = app.State.Settings.ShortcutEnabled;
        app.SetCapture(CaptureCheck.IsChecked == true);
        app.SettingsChanged();
    }
    private void ShortcutSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || updating || ShortcutCombo.SelectedItem is not ComboBoxItem item) return;
        app.State.Settings.Shortcut = item.Tag?.ToString() ?? "Win+V";
        app.SettingsChanged();
    }

    private void HistorySetting_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || updating) return;
        if (LimitCombo.SelectedItem is ComboBoxItem limit && int.TryParse(limit.Tag?.ToString(), out var count)) app.State.Settings.MaxHistory = count;
        if (DaysCombo.SelectedItem is ComboBoxItem days && int.TryParse(days.Tag?.ToString(), out var duration)) app.State.Settings.RetentionDays = duration;
        app.Store.Prune(app.State);
        app.SaveSoon();
        RefreshHistory();
    }
    private void Pause_Click(object sender, RoutedEventArgs e) => app.SetCapture(!app.State.Settings.CaptureEnabled);
    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "¿Vaciar el historial? Se conservarán los favoritos.", "Vaciar historial", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        app.State.Entries.RemoveAll(entry => !entry.IsFavorite);
        app.SaveSoon(); RefreshHistory();
    }
    private void OpenData_Click(object sender, RoutedEventArgs e)
    {
        try { Directory.CreateDirectory(app.Store.DataDirectory); Process.Start(new ProcessStartInfo { FileName = app.Store.DataDirectory, UseShellExecute = true }); }
        catch (Exception ex) { ShowStatus("No se pudo abrir la carpeta: " + ex.Message); }
    }
    private void Hide_Click(object sender, RoutedEventArgs e) => app.HidePanel();
    private void Window_Closing(object? sender, CancelEventArgs e) { if (!app.IsExiting) { e.Cancel = true; app.HidePanel(); } }
    private void Header_Drag(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed && FindParent<Button>(e.OriginalSource as DependencyObject) == null) DragMove(); }
    private async void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (LargeImagePopup.IsOpen) CloseImagePreview();
            else if (HistoryView.Visibility == Visibility.Visible && SearchBar.Visibility == Visibility.Visible && SearchBox.IsKeyboardFocusWithin)
                SetSearchExpanded(false);
            else
                app.HidePanel();
            e.Handled = true;
        }
        else if (SettingsView.Visibility != Visibility.Visible)
        {
            if (filter is not ("Emoji" or "Symbol" or "Gif") && (e.Key == Key.Down || e.Key == Key.Up) && (SearchBox.IsKeyboardFocusWithin || HistoryList.IsKeyboardFocusWithin))
            {
                HistoryList.SelectedIndex = Math.Clamp(HistoryList.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, Math.Max(0, HistoryList.Items.Count - 1));
                if (HistoryList.SelectedItem != null) HistoryList.ScrollIntoView(HistoryList.SelectedItem);
                e.Handled = true;
            }
            else if (filter is not ("Emoji" or "Symbol" or "Gif") && e.Key == Key.Enter && FindParent<Button>(Keyboard.FocusedElement as DependencyObject) == null && (SearchBox.IsKeyboardFocusWithin || HistoryList.IsKeyboardFocusWithin || Editor.IsKeyboardFocusWithin && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))
            { e.Handled = true; await Paste(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)); }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { SetSearchExpanded(true); e.Handled = true; }
        }
    }
}
