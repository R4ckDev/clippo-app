using System;
using System.Linq;
using System.Runtime.InteropServices;
using Clippo.Services;

internal static class Program
{
    private static readonly IntPtr External = new(1234);
    private static readonly HotkeyModifiers None = new(false, false, false, false, false);
    private static readonly HotkeyModifiers Ctrl = new(true, false, false, false, false);
    private static readonly HotkeyModifiers CtrlShift = new(true, true, false, false, false);
    private static readonly HotkeyModifiers LeftWin = new(false, false, false, true, false);
    private static readonly HotkeyModifiers RightWin = new(false, false, false, false, true);
    private static int passed;
    private static int failed;

    private static int Main()
    {
        // Simula decisiones y secuencias: no instala hooks ni envía teclas Win reales.
        Check("Ctrl+V stays native by default, including key-up", () =>
        {
            var policy = new HotkeyPolicy();
            Assert(!Down(policy, Ctrl).Handled && !Up(policy, Ctrl).Handled);
        });
        Check("Ctrl+Shift+V stays native by default", () => Assert(!Down(new(), CtrlShift).Handled));
        Check("Left Win+V opens Clippo for the external target", () => AssertOpen(Down(new(), LeftWin), External));
        Check("Right Win+V opens Clippo for the external target", () => AssertOpen(Down(new(), RightWin), External));
        Check("Win+V also opens from Clippo without capturing itself as paste target", () => AssertOpen(Down(new(), LeftWin, own: true), IntPtr.Zero));
        Check("Win+V override can be disabled independently", () => Assert(!Down(new(), LeftWin, winEnabled: false).Handled));
        Check("Disabling Ctrl+V does not disable Win+V", () => AssertOpen(Down(new(), LeftWin, ctrlEnabled: false), External));
        Check("Disabling Win+V does not disable optional Ctrl+V", () => Assert(Down(new(), Ctrl, ctrlEnabled: true, winEnabled: false).Action == HotkeyAction.OpenPanel));
        Check("Win+Shift+V is not consumed", () => Assert(!Down(new(), LeftWin with { Shift = true }).Handled));
        Check("Win+Alt+V is not consumed", () => Assert(!Down(new(), LeftWin with { Alt = true }).Handled));
        Check("Win+Ctrl+V is not consumed even when both overrides are on", () => Assert(!Down(new(), LeftWin with { Control = true }, ctrlEnabled: true).Handled));
        Check("Other Windows shortcuts keep both their down and up events", () =>
        {
            var policy = new HotkeyPolicy();
            foreach (int key in new[] { NativeMethods.VkLWin, NativeMethods.VkRWin, 0x45, 0x44, 0x4C, 0x09 })
            {
                Assert(!policy.Evaluate(key, true, false, false, LeftWin, false, true, false, External).Handled);
                Assert(!policy.Evaluate(key, false, true, false, None, false, true, false, External).Handled);
            }
        });
        Check("A lone Windows key keeps its down and up events", () =>
        {
            var policy = new HotkeyPolicy();
            Assert(!policy.Evaluate(NativeMethods.VkLWin, true, false, false, None, false, true, false, External).Handled);
            Assert(!policy.Evaluate(NativeMethods.VkLWin, false, true, false, LeftWin, false, true, false, External).Handled);
        });
        Check("Holding Win+V produces one panel event and one Start-menu mask", () =>
        {
            var policy = new HotkeyPolicy();
            var initial = Down(policy, LeftWin);
            Assert(initial.Action == HotkeyAction.OpenPanel && initial.MaskStartMenu);
            for (int repeat = 0; repeat < 20; repeat++)
            {
                var repeated = Down(policy, LeftWin);
                Assert(repeated.Handled && repeated.Action == HotkeyAction.None && !repeated.MaskStartMenu);
            }
            Assert(Up(policy, LeftWin).Handled);
            AssertOpen(Down(policy, LeftWin), External);
        });
        Check("Releasing Win before V never swallows a modifier release", () =>
        {
            var policy = new HotkeyPolicy();
            Down(policy, LeftWin);
            var releaseWin = policy.Evaluate(NativeMethods.VkLWin, false, true, false, LeftWin, false, true, false, External);
            Assert(!releaseWin.Handled);
            Assert(Up(policy, None).Handled);
            Assert(!Down(policy, None).Handled);
        });
        Check("Disabling shortcuts while V is held still pairs its consumed key-up", () =>
        {
            var policy = new HotkeyPolicy();
            Down(policy, LeftWin);
            Assert(Up(policy, None, winEnabled: false).Handled);
            Assert(!Down(policy, LeftWin, winEnabled: false).Handled);
        });
        Check("Injected Win+V is passed through without changing physical policy state", () =>
        {
            var policy = new HotkeyPolicy();
            Assert(!policy.Evaluate(NativeMethods.VkV, true, false, true, LeftWin, false, true, false, External).Handled);
            Assert(!Up(policy, None).Handled);
            AssertOpen(Down(policy, LeftWin), External);
        });
        Check("An injected V-up cannot release a consumed physical V", () =>
        {
            var policy = new HotkeyPolicy();
            Down(policy, LeftWin);
            Assert(!policy.Evaluate(NativeMethods.VkV, false, true, true, LeftWin, false, true, false, External).Handled);
            Assert(Down(policy, LeftWin).Action == HotkeyAction.None);
            Assert(Up(policy, None).Handled);
        });
        Check("Optional Ctrl+V opens Clippo and does not request a Start-menu mask", () =>
        {
            var result = Down(new(), Ctrl, ctrlEnabled: true);
            Assert(result.Handled && result.Action == HotkeyAction.OpenPanel && !result.MaskStartMenu && result.Target == External);
        });
        Check("Optional Ctrl+V keeps ordinary editing inside Clippo", () => Assert(!Down(new(), Ctrl, ctrlEnabled: true, own: true).Handled));
        Check("Optional Ctrl+Shift+V requests direct paste outside Clippo", () => Assert(Down(new(), CtrlShift, ctrlEnabled: true).Action == HotkeyAction.PasteCurrent));
        Check("AltGr/Ctrl+Alt+V is not consumed", () => Assert(!Down(new(), Ctrl with { Alt = true }, ctrlEnabled: true).Handled));
        Check("An ordinary V and an unmatched V-up are passed through", () =>
        {
            var policy = new HotkeyPolicy();
            Assert(!Down(policy, None).Handled && !Up(policy, None).Handled);
        });
        Check("Win+V can open without a foreground target", () => AssertOpen(Down(new(), LeftWin, target: IntPtr.Zero), IntPtr.Zero));
        Check("Optional Ctrl+V refuses a missing paste target", () => Assert(!Down(new(), Ctrl, ctrlEnabled: true, target: IntPtr.Zero).Handled));
        Check("Both physical Win keys may be held without swallowing their releases", () =>
        {
            var policy = new HotkeyPolicy();
            AssertOpen(Down(policy, LeftWin with { RightWindows = true }), External);
            foreach (int key in new[] { NativeMethods.VkLWin, NativeMethods.VkRWin })
                Assert(!policy.Evaluate(key, false, true, false, None, false, true, false, External).Handled);
            Assert(Up(policy, None).Handled);
        });
        Check("The Start-menu mask is a balanced tagged Ctrl pair, never a synthetic Win key", () =>
        {
            var mask = NativeMethods.CreateStartMenuMaskInputs();
            Assert(mask.Length == 2);
            Assert(mask.All(input => input.Type == NativeMethods.InputKeyboard && input.Data.Keyboard.VirtualKey == NativeMethods.VkControl && input.Data.Keyboard.ExtraInfo == NativeMethods.OwnInputMarker));
            Assert(mask[0].Data.Keyboard.Flags == 0 && mask[1].Data.Keyboard.Flags == NativeMethods.KeyeventfKeyup);
        });
        Check("Native INPUT layout matches the current Windows architecture", () => Assert(Marshal.SizeOf<NativeMethods.Input>() == (IntPtr.Size == 8 ? 40 : 28)));
        Check("Popup opens beside cursor in the middle of the screen", () => Assert(PopupPlacement.Calculate(500, 300, 0, 0, 1920, 1080, 350, 440) == (510, 310)));
        Check("Popup flips left of cursor at the right edge", () => Assert(PopupPlacement.Calculate(1900, 300, 0, 0, 1920, 1080, 350, 440) == (1540, 310)));
        Check("Popup flips above cursor at the bottom edge", () => Assert(PopupPlacement.Calculate(500, 1050, 0, 0, 1920, 1080, 350, 440) == (510, 600)));
        Check("Popup stays inside a monitor with negative coordinates", () => Assert(PopupPlacement.Calculate(-1900, 20, -1920, 0, 0, 1080, 350, 440) == (-1890, 30)));
        Check("Popup clamps to work area on a small monitor", () => Assert(PopupPlacement.Calculate(470, 390, 0, 0, 500, 500, 350, 440) == (110, 8)));
        Check("All four selectable shortcuts parse", () =>
        {
            foreach (string value in new[] { "Win+V", "Ctrl+Shift+V", "Alt+Shift+V", "Ctrl+V" })
                Assert(ShortcutGesture.TryParse(value, out var gesture) && gesture.Key == NativeMethods.VkV);
            Assert(!ShortcutGesture.TryParse("Win+L", out _));
        });
        Check("Configured Win+V opens near cursor target and consumes its V-up", () =>
        {
            var policy = new HotkeyPolicy();
            ShortcutGesture.TryParse("Win+V", out var gesture);
            var result = policy.EvaluateConfigured(NativeMethods.VkV, true, false, false, LeftWin, gesture, false, External);
            AssertOpen(result, External);
            Assert(policy.EvaluateConfigured(NativeMethods.VkV, false, true, false, None, null, false, External).Handled);
        });
        Check("Configured Ctrl+Shift+V opens panel and leaves Ctrl+V native", () =>
        {
            var policy = new HotkeyPolicy();
            ShortcutGesture.TryParse("Ctrl+Shift+V", out var gesture);
            Assert(!policy.EvaluateConfigured(NativeMethods.VkV, true, false, false, Ctrl, gesture, false, External).Handled);
            var result = policy.EvaluateConfigured(NativeMethods.VkV, true, false, false, CtrlShift, gesture, false, External);
            Assert(result.Handled && result.Action == HotkeyAction.OpenPanel && !result.MaskStartMenu);
        });
        Check("Configured Alt+Shift+V requires the exact modifiers", () =>
        {
            ShortcutGesture.TryParse("Alt+Shift+V", out var gesture);
            var policy = new HotkeyPolicy();
            Assert(!policy.EvaluateConfigured(NativeMethods.VkV, true, false, false, CtrlShift, gesture, false, External).Handled);
            Assert(policy.EvaluateConfigured(NativeMethods.VkV, true, false, false, new(false, true, true, false, false), gesture, false, External).Action == HotkeyAction.OpenPanel);
        });
        Check("Configured Ctrl+V stays editable inside Clippo", () =>
        {
            ShortcutGesture.TryParse("Ctrl+V", out var gesture);
            var policy = new HotkeyPolicy();
            Assert(!policy.EvaluateConfigured(NativeMethods.VkV, true, false, false, Ctrl, gesture, true, External).Handled);
            Assert(policy.EvaluateConfigured(NativeMethods.VkV, true, false, false, Ctrl, gesture, false, External).Action == HotkeyAction.OpenPanel);
        });
        Check("Disabled and injected configured shortcuts pass through", () =>
        {
            ShortcutGesture.TryParse("Win+V", out var gesture);
            var policy = new HotkeyPolicy();
            Assert(!policy.EvaluateConfigured(NativeMethods.VkV, true, false, false, LeftWin, null, false, External).Handled);
            Assert(!policy.EvaluateConfigured(NativeMethods.VkV, true, false, true, LeftWin, gesture, false, External).Handled);
        });
        Console.WriteLine($"{passed} hotkey and popup placement checks passed; {failed} failed. No keyboard input was injected.");
        return failed == 0 ? 0 : 1;
    }

    private static HotkeyDecision Down(HotkeyPolicy policy, HotkeyModifiers modifiers, bool ctrlEnabled = false, bool winEnabled = true, bool own = false, IntPtr? target = null)
        => policy.Evaluate(NativeMethods.VkV, true, false, false, modifiers, ctrlEnabled, winEnabled, own, target ?? External);
    private static HotkeyDecision Up(HotkeyPolicy policy, HotkeyModifiers modifiers, bool ctrlEnabled = false, bool winEnabled = true)
        => policy.Evaluate(NativeMethods.VkV, false, true, false, modifiers, ctrlEnabled, winEnabled, false, External);
    private static void AssertOpen(HotkeyDecision decision, IntPtr target)
        => Assert(decision.Handled && decision.Action == HotkeyAction.OpenPanel && decision.MaskStartMenu && decision.Target == target);
    private static void Assert(bool condition)
    {
        if (!condition) throw new Exception("Unexpected shortcut behavior");
    }
    private static void Check(string name, Action test)
    {
        try { test(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception exception) { failed++; Console.Error.WriteLine("FAIL " + name + ": " + exception.Message); }
    }
}
