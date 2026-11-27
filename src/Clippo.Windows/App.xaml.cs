using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Clippo.Models;
using Clippo.Services;
using Forms = System.Windows.Forms;

namespace Clippo;

public partial class App : Application
{
    private Mutex? instanceMutex;
    private EventWaitHandle? openSignal;
    private EventWaitHandle? quitSignal;
    private RegisteredWaitHandle? quitRegistration;
    private RegisteredWaitHandle? signalRegistration;
    private ClipboardMonitor? monitor;
    private KeyboardService? keyboard;
    private Forms.NotifyIcon? tray;
    private Icon? trayIcon;
    private DispatcherTimer? saveTimer;
    private Task? saveTask;
    private bool storeAvailable = true;
    private bool dirty;
    private IntPtr windowHandle;
    private Forms.ToolStripMenuItem? captureMenu;
    private Forms.ToolStripMenuItem? shortcutMenu;

    public AppState State { get; private set; } = new();
    public ClipboardStore Store { get; private set; } = null!;
    public MainWindow Panel { get; private set; } = null!;
    public bool IsDemo { get; private set; }
    public bool IsExiting { get; private set; }
    public bool CanSave => storeAvailable;
    public IntPtr PasteTarget { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        IsDemo = e.Args.Contains("--demo");
        var identity = "Local\\Clippo.Clipboard.v1" + (IsDemo ? ".Demo" : "");
        if (e.Args.Contains("--quit"))
        {
            try { using var signal = EventWaitHandle.OpenExisting(identity + ".Quit"); signal.Set(); }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException) { Shutdown(1); return; }
            Shutdown();
            return;
        }
        instanceMutex = new Mutex(true, identity + ".Instance", out var first);
        openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, identity + ".Open");
        if (!first)
        {
            if (!e.Args.Contains("--startup")) openSignal.Set();
            Shutdown();
            return;
        }

        quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, identity + ".Quit");
        quitRegistration = ThreadPool.RegisterWaitForSingleObject(quitSignal, (_, _) => Dispatcher.BeginInvoke(new Action(ExitApp)), null, Timeout.Infinite, false);

        string? startupError = null;
        Store = new ClipboardStore(IsDemo ? Path.Combine(AppContext.BaseDirectory, "demo-data") : null);
        try { State = IsDemo ? CreateDemoState() : Store.Load(); }
        catch (Exception ex) when (ex is IOException || ex is System.Security.Cryptography.CryptographicException || ex is UnauthorizedAccessException)
        {
            storeAvailable = false;
            State.Settings.CaptureEnabled = false;
            startupError = ex.Message;
        }

        if (IsExiting) return;
        var migratedShortcuts = State.Settings.ShortcutSchemaVersion < 2;
        if (State.Settings.ShortcutSchemaVersion < 1)
        {
            State.Settings.OverrideCtrlV = false;
            State.Settings.OverrideWinV = true;
        }
        if (migratedShortcuts)
        {
            State.Settings.ShortcutEnabled = State.Settings.OverrideWinV || State.Settings.OverrideCtrlV;
            State.Settings.Shortcut = State.Settings.OverrideWinV ? "Win+V" :
                State.Settings.OverrideCtrlV ? "Ctrl+V" : "Win+V";
            State.Settings.ShortcutSchemaVersion = 2;
        }
        try { if (!IsDemo) State.Settings.StartWithWindows = StartupService.IsEnabled(); }
        catch (Exception) { }
        WindowsAppearance.Apply();
        Panel = new MainWindow(this);
        if (IsDemo) Panel.ShowInTaskbar = true;
        MainWindow = Panel;
        windowHandle = new WindowInteropHelper(Panel).EnsureHandle();
        saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); QueueSave(); };
        signalRegistration = ThreadPool.RegisterWaitForSingleObject(openSignal, (_, _) => Dispatcher.BeginInvoke(new Action(() => ShowPanel())), null, Timeout.Infinite, false);
        CreateTray();
        if (migratedShortcuts) SaveSoon();
        if (!IsDemo)
        {
            try
            {
                monitor = new ClipboardMonitor(windowHandle) { Enabled = State.Settings.CaptureEnabled && storeAvailable };
                monitor.EntryCaptured += entry =>
                {
                    Store.AddOrUpdate(State, entry);
                    SaveSoon();
                    Panel.RefreshHistory();
                };
                monitor.Error += SetStatus;
                keyboard = new KeyboardService(() => State.Settings.ShortcutEnabled &&
                    ShortcutGesture.TryParse(State.Settings.Shortcut, out var gesture) ? gesture : null,
                    IsOwnWindow);
                keyboard.PasteRequested += target => ShowPanel(target);
                keyboard.DirectPasteRequested += async target =>
                {
                    if (!await PasteService.PasteCurrentAsync(target))
                        Notify("No se pudo pegar", "Vuelve a intentarlo con la aplicación de destino activa.");
                };
                keyboard.Start();
            }
            catch (Exception ex)
            {
                State.Settings.ShortcutEnabled = false;
                if (monitor == null) State.Settings.CaptureEnabled = false;
                Notify("Clippo necesita atención", ex.Message);
                SetStatus(ex.Message);
            }
        }
        Panel.RefreshHistory();
        UpdateTray();
        if (e.Args.Contains("--show") || IsDemo && !e.Args.Contains("--startup")) ShowPanel();
        else if (!e.Args.Contains("--startup")) Notify("Clippo está en tu bandeja", "Win + V abre Clippo. Usa el icono de Clippo para abrir los ajustes o salir.");
        if (!string.IsNullOrEmpty(Store.LoadWarning)) Notify("Historial recuperado", Store.LoadWarning);
        if (startupError != null)
        {
            Notify("Historial no disponible", startupError);
            SetStatus("No se pudo abrir el historial. Los archivos originales se conservaron.");
        }
    }

    private bool IsOwnWindow(IntPtr handle)
    {
        if (handle == windowHandle) return true;
        NativeMethods.GetWindowThreadProcessId(handle, out var pid);
        return pid == Environment.ProcessId;
    }

    public void ShowPanel(IntPtr target = default, bool settings = false)
    {
        if (IsExiting) return;
        WindowsAppearance.Apply(Panel);
        PasteTarget = target != IntPtr.Zero && !IsOwnWindow(target) ? target : IntPtr.Zero;
        var cursor = Forms.Cursor.Position;
        var area = Forms.Screen.FromPoint(cursor).WorkingArea;
        var scale = System.Windows.Media.VisualTreeHelper.GetDpi(Panel);
        Panel.Width = Math.Min(350, Math.Max(330, area.Width / scale.DpiScaleX - 24));
        Panel.Height = Math.Min(470, Math.Max(420, area.Height / scale.DpiScaleY - 24));
        bool wasVisible = Panel.IsVisible;
        if (!wasVisible)
        {
            Panel.Opacity = 0;
            Panel.Show();
        }
        Panel.WindowState = WindowState.Normal;
        NativeMethods.ShowWindow(windowHandle, 5);
        // Win32 coordinates are physical pixels. WPF Left/Top are DIPs and can be
        // wrong on a second monitor with another scale, so position the HWND.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!NativeMethods.GetWindowRect(windowHandle, out var rect)) break;
            var placement = PopupPlacement.Calculate(cursor.X, cursor.Y,
                area.Left, area.Top, area.Right, area.Bottom, rect.Width, rect.Height);
            if (!NativeMethods.SetWindowPos(windowHandle, IntPtr.Zero, placement.X, placement.Y, 0, 0,
                    NativeMethods.SwpNoSize | NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate)) break;
        }
        if (!wasVisible) Panel.Opacity = 1;
        Panel.Topmost = true;
        Panel.Activate();
        NativeMethods.SetForegroundWindow(windowHandle);
        Panel.Topmost = false;
        Panel.Open(settings);
    }

    public void HidePanel()
    {
        Panel.OnPanelHidden();
        Panel.Hide();
        // El guardado programado continúa mientras Clippo permanece en la bandeja.
    }

    public void SetCapture(bool enabled)
    {
        State.Settings.CaptureEnabled = enabled && storeAvailable;
        if (monitor != null) monitor.Enabled = State.Settings.CaptureEnabled;
        SaveSoon();
        UpdateTray();
        Panel.RefreshStatus();
    }

    public void SettingsChanged()
    {
        if (monitor != null) monitor.Enabled = State.Settings.CaptureEnabled && storeAvailable;
        SaveSoon();
        UpdateTray();
        Panel.RefreshStatus();
    }

    public void SaveSoon()
    {
        if (IsDemo || !storeAvailable) return;
        dirty = true;
        saveTimer?.Stop();
        saveTimer?.Start();
    }

    public void Flush()
    {
        if (IsDemo || !storeAvailable) return;
        saveTimer?.Stop();
        try { saveTask?.GetAwaiter().GetResult(); }
        catch { dirty = true; }
        if (!dirty) return;
        try { Store.Save(CreateSaveSnapshot()); dirty = false; }
        catch (Exception ex) { ReportSaveError(ex); }
    }

    private void QueueSave()
    {
        if (!dirty || IsDemo || !storeAvailable || IsExiting || saveTask is { IsCompleted: false }) return;
        AppState snapshot;
        try { snapshot = CreateSaveSnapshot(); }
        catch (Exception ex) { ReportSaveError(ex); return; }
        dirty = false;
        var task = Task.Run(() => Store.Save(snapshot));
        saveTask = task;
        _ = task.ContinueWith(completed =>
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsExiting || !ReferenceEquals(saveTask, completed)) return;
                if (completed.IsFaulted)
                {
                    dirty = true;
                    ReportSaveError(completed.Exception!.GetBaseException());
                }
                else if (dirty) saveTimer?.Start();
            }));
        }, TaskScheduler.Default);
    }

    private AppState CreateSaveSnapshot()
    {
        var settings = State.Settings;
        return new AppState
        {
            Settings = new AppSettings
            {
                CaptureEnabled = settings.CaptureEnabled,
                OverrideCtrlV = settings.OverrideCtrlV,
                OverrideWinV = settings.OverrideWinV,
                ShortcutSchemaVersion = settings.ShortcutSchemaVersion,
                ShortcutEnabled = settings.ShortcutEnabled,
                Shortcut = settings.Shortcut,
                StartWithWindows = settings.StartWithWindows,
                MaxHistory = settings.MaxHistory,
                RetentionDays = settings.RetentionDays,
            },
            Folders = State.Folders.ToList(),
            Entries = State.Entries.Select(entry => new ClipboardEntry
            {
                Id = entry.Id, Kind = entry.Kind, Text = entry.Text, Title = entry.Title,
                Html = entry.Html, Rtf = entry.Rtf, ImageBytes = entry.ImageBytes,
                SourceApp = entry.SourceApp, ContentHash = entry.ContentHash,
                Folder = entry.Folder, Tags = entry.Tags.ToList(), IsFavorite = entry.IsFavorite,
                CreatedAt = entry.CreatedAt, LastUsedAt = entry.LastUsedAt,
                ImageWidth = entry.ImageWidth, ImageHeight = entry.ImageHeight,
            }).ToList(),
        };
    }

    private void ReportSaveError(Exception ex)
    {
        SetStatus("No se pudo guardar: " + ex.Message);
        Notify("El historial no se guardó", ex.Message);
    }

    public void SetStatus(string message) => Panel?.ShowStatus(message);

    private void CreateTray()
    {
        var resource = GetResourceStream(new Uri("pack://application:,,,/Assets/Clippo.ico"));
        if (resource == null) throw new InvalidOperationException("No se encontró el icono de Clippo.");
        using (var stream = resource.Stream)
        using (var icon = new Icon(stream)) trayIcon = (Icon)icon.Clone();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir Clippo", null, (_, _) => ShowPanel());
        menu.Items.Add("Ajustes", null, (_, _) => ShowPanel(settings: true));
        menu.Items.Add(new Forms.ToolStripSeparator());
        captureMenu = new Forms.ToolStripMenuItem("Capturar portapapeles", null, (_, _) => SetCapture(!State.Settings.CaptureEnabled));
        shortcutMenu = new Forms.ToolStripMenuItem("Atajo de Clippo", null, (_, _) => { State.Settings.ShortcutEnabled = !State.Settings.ShortcutEnabled; SettingsChanged(); });
        menu.Items.Add(captureMenu);
        menu.Items.Add(shortcutMenu);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Salir de Clippo", null, (_, _) => ExitApp());
        tray = new Forms.NotifyIcon { Icon = trayIcon, Text = IsDemo ? "Clippo · Demostración" : "Clippo · Tu portapapeles, mejor", Visible = true, ContextMenuStrip = menu };
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowPanel(); };
    }

    private void UpdateTray()
    {
        if (captureMenu != null) captureMenu.Checked = State.Settings.CaptureEnabled;
        if (shortcutMenu != null)
        {
            shortcutMenu.Text = "Atajo: " + State.Settings.Shortcut.Replace("+", " + ");
            shortcutMenu.Checked = State.Settings.ShortcutEnabled;
        }
        if (tray != null) tray.Text = IsDemo ? "Clippo · Demostración" : State.Settings.CaptureEnabled ? "Clippo · Captura activa" : "Clippo · Captura pausada";
    }

    private void Notify(string title, string text)
    {
        if (tray == null || IsDemo) return;
        tray.ShowBalloonTip(3500, title, text, Forms.ToolTipIcon.Info);
    }

    public void ExitApp()
    {
        if (IsExiting) return;
        IsExiting = true;
        Flush();
        keyboard?.Dispose();
        monitor?.Dispose();
        signalRegistration?.Unregister(null);
        quitRegistration?.Unregister(null);
        saveTimer?.Stop();
        tray?.Dispose();
        trayIcon?.Dispose();
        openSignal?.Dispose();
        quitSignal?.Dispose();
        instanceMutex?.Dispose();
        Shutdown();
    }

    private static AppState CreateDemoState()
    {
        var state = new AppState();
        state.Entries.Add(new ClipboardEntry { Title = "Las ideas merecen una segunda vida", Text = "Las ideas merecen una segunda vida.\n\nGuarda esa frase, ese enlace o esa imagen que no quieres perder. Clippo lo mantiene todo a mano, para que tú sigas con lo tuyo.", Kind = ClipKind.Text, SourceApp = "Bloc de notas", Tags = new() { "inspiración", "proyecto" }, Folder = "Ideas", IsFavorite = true });
        state.Entries.Add(new ClipboardEntry { Text = "https://learn.microsoft.com/windows/", Kind = ClipKind.Link, SourceApp = "Microsoft Edge", Folder = "Trabajo", CreatedAt = DateTimeOffset.Now.AddMinutes(-8) });
        state.Entries.Add(new ClipboardEntry { Title = "Lo que sigue", Text = "Revisar la propuesta\nPreparar los bocetos\nCompartir las primeras ideas", SourceApp = "Bloc de notas", Folder = "Trabajo", CreatedAt = DateTimeOffset.Now.AddMinutes(-14) });
        state.Entries.Add(new ClipboardEntry { Text = "Un lugar para todo lo que quieres volver a encontrar.", SourceApp = "Microsoft Edge", Tags = new() { "notas" }, CreatedAt = DateTimeOffset.Now.AddMinutes(-32) });
        return state;
    }
}
