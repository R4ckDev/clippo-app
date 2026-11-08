using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Clippo.Services;

public sealed class KeyboardService : IDisposable
{
    private readonly Func<bool> overrideCtrlV;
    private readonly Func<bool> overrideWinV;
    private readonly Func<ShortcutGesture?>? selectedShortcut;
    private readonly Func<IntPtr, bool> isOwnWindow;
    private readonly Dispatcher dispatcher;
    private readonly NativeMethods.HookProc callback;
    private readonly HotkeyPolicy policy = new();
    private Thread? hookThread;
    private Dispatcher? hookDispatcher;
    private IntPtr hook;
    private int notificationPending;
    private volatile bool disposed;

    public event Action<IntPtr>? PasteRequested;
    public event Action<IntPtr>? DirectPasteRequested;

    public KeyboardService(Func<bool> overrideCtrlV, Func<IntPtr, bool> isOwnWindow, Func<bool>? overrideWinV = null)
    {
        this.overrideCtrlV = overrideCtrlV;
        this.overrideWinV = overrideWinV ?? (() => true);
        this.isOwnWindow = isOwnWindow;
        dispatcher = Dispatcher.CurrentDispatcher;
        callback = HandleKeyboard;
    }

    internal KeyboardService(Func<ShortcutGesture?> selectedShortcut, Func<IntPtr, bool> isOwnWindow)
        : this(() => false, isOwnWindow, () => false)
    {
        this.selectedShortcut = selectedShortcut;
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (hook != IntPtr.Zero) return;
        var ready = new ManualResetEventSlim();
        Exception? startupError = null;
        hookThread = new Thread(() =>
        {
            try
            {
                hookDispatcher = Dispatcher.CurrentDispatcher;
                hook = NativeMethods.SetWindowsHookEx(NativeMethods.WhKeyboardLl, callback, NativeMethods.GetModuleHandle(null), 0);
                if (hook == IntPtr.Zero) startupError = new Win32Exception(Marshal.GetLastWin32Error(), "No se pudieron activar los atajos de Clippo.");
                ready.Set();
                if (hook != IntPtr.Zero && !disposed) Dispatcher.Run();
            }
            catch (Exception ex) { startupError = ex; ready.Set(); }
            finally
            {
                if (hook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            }
        }) { IsBackground = true, Name = "Clippo clipboard shortcuts" };
        hookThread.Start();
        if (!ready.Wait(TimeSpan.FromSeconds(3)))
        {
            Dispose();
            throw new TimeoutException("Windows no respondió al activar los atajos de Clippo.");
        }
        if (startupError is not null) throw startupError;
    }

    private IntPtr HandleKeyboard(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
        try
        {
            var key = Marshal.PtrToStructure<NativeMethods.KeyboardHookData>(lParam);
            // El pegado y la máscara de Inicio que generamos deben atravesar el hook.
            if (key.VirtualKey != NativeMethods.VkV ||
                (key.Flags & NativeMethods.LlkhfInjected) != 0)
                return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);

            int message = wParam.ToInt32();
            bool down = message == NativeMethods.WmKeyDown || message == NativeMethods.WmSysKeyDown;
            bool up = message == NativeMethods.WmKeyUp || message == NativeMethods.WmSysKeyUp;
            var target = NativeMethods.GetForegroundWindow();
            var modifiers = new HotkeyModifiers(
                NativeMethods.IsKeyDown(NativeMethods.VkControl),
                NativeMethods.IsKeyDown(NativeMethods.VkShift),
                NativeMethods.IsKeyDown(NativeMethods.VkMenu),
                NativeMethods.IsKeyDown(NativeMethods.VkLWin),
                NativeMethods.IsKeyDown(NativeMethods.VkRWin));
            bool ownWindow = target != IntPtr.Zero && isOwnWindow(target);
            var decision = selectedShortcut is null
                ? policy.Evaluate((int)key.VirtualKey, down, up, false, modifiers,
                    overrideCtrlV(), overrideWinV(), ownWindow, target)
                : policy.EvaluateConfigured((int)key.VirtualKey, down, up, false, modifiers,
                    selectedShortcut(), ownWindow, target);
            if (!decision.Handled) return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);

            // Ctrl de ida y vuelta cancela el menú de Inicio producido por un Win sin letra.
            // Win-up nunca se bloquea ni se sintetiza: Windows recibe su liberación física.
            if (decision.MaskStartMenu) NativeMethods.TryMaskStartMenu();
            if (decision.Action != HotkeyAction.None && Interlocked.Exchange(ref notificationPending, 1) == 0)
            {
                dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    Interlocked.Exchange(ref notificationPending, 0);
                    if (disposed || hook == IntPtr.Zero) return;
                    if (decision.Action == HotkeyAction.PasteCurrent) DirectPasteRequested?.Invoke(decision.Target);
                    else PasteRequested?.Invoke(decision.Target);
                }));
            }
            return new IntPtr(1);
        }
        catch
        {
            // Un fallo del panel nunca debe bloquear el resto del teclado.
            policy.Reset();
        }
        return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (hookDispatcher is { HasShutdownStarted: false })
            hookDispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => hookDispatcher.InvokeShutdown()));
        if (hookThread is { IsAlive: true } && Thread.CurrentThread != hookThread) hookThread.Join(500);
    }
}
