using System;

namespace Clippo.Services;

internal readonly record struct HotkeyModifiers(bool Control, bool Shift, bool Alt, bool LeftWindows, bool RightWindows)
{
    internal bool Windows => LeftWindows || RightWindows;
}

internal readonly record struct ShortcutGesture(int Key, bool Control, bool Shift, bool Alt, bool Windows)
{
    internal static bool TryParse(string? value, out ShortcutGesture gesture)
    {
        gesture = value switch
        {
            "Win+V" => new(NativeMethods.VkV, false, false, false, true),
            "Ctrl+Shift+V" => new(NativeMethods.VkV, true, true, false, false),
            "Alt+Shift+V" => new(NativeMethods.VkV, false, true, true, false),
            "Ctrl+V" => new(NativeMethods.VkV, true, false, false, false),
            _ => default
        };
        return gesture.Key != 0;
    }

    internal bool Matches(HotkeyModifiers modifiers) =>
        modifiers.Control == Control && modifiers.Shift == Shift &&
        modifiers.Alt == Alt && modifiers.Windows == Windows;
}

internal enum HotkeyAction { None, OpenPanel, PasteCurrent }

internal readonly record struct HotkeyDecision(bool Handled, HotkeyAction Action, IntPtr Target, bool MaskStartMenu);

// Solo decide sobre la V del atajo. Las teclas modificadoras siempre llegan a Windows,
// incluida su liberación, para que un atajo consumido nunca deje Win o Ctrl atascado.
internal sealed class HotkeyPolicy
{
    private bool swallowingV;
    private int swallowingConfiguredKey;

    internal HotkeyDecision EvaluateConfigured(int virtualKey, bool down, bool up, bool injected,
        HotkeyModifiers modifiers, ShortcutGesture? selected, bool ownWindow, IntPtr target)
    {
        if (injected || (!down && !up)) return default;
        if (virtualKey == swallowingConfiguredKey)
        {
            if (up) swallowingConfiguredKey = 0;
            return new HotkeyDecision(true, HotkeyAction.None, IntPtr.Zero, false);
        }
        if (!down || selected is not { } gesture || virtualKey != gesture.Key ||
            !gesture.Matches(modifiers) || ownWindow && !gesture.Windows ||
            target == IntPtr.Zero && !gesture.Windows)
            return default;
        swallowingConfiguredKey = virtualKey;
        return new HotkeyDecision(true, HotkeyAction.OpenPanel,
            ownWindow ? IntPtr.Zero : target, gesture.Windows);
    }

    internal HotkeyDecision Evaluate(int virtualKey, bool down, bool up, bool injected,
        HotkeyModifiers modifiers, bool overrideCtrlV, bool overrideWinV, bool ownWindow, IntPtr target)
    {
        if (injected || virtualKey != NativeMethods.VkV || (!down && !up)) return default;
        if (swallowingV)
        {
            if (up) swallowingV = false;
            return new HotkeyDecision(true, HotkeyAction.None, IntPtr.Zero, false);
        }
        if (!down) return default;

        if (overrideWinV && modifiers.Windows && !modifiers.Control && !modifiers.Shift && !modifiers.Alt)
        {
            swallowingV = true;
            return new HotkeyDecision(true, HotkeyAction.OpenPanel, ownWindow ? IntPtr.Zero : target, true);
        }
        if (overrideCtrlV && modifiers.Control && !modifiers.Windows && !modifiers.Alt && !ownWindow && target != IntPtr.Zero)
        {
            swallowingV = true;
            return new HotkeyDecision(true, modifiers.Shift ? HotkeyAction.PasteCurrent : HotkeyAction.OpenPanel, target, false);
        }
        return default;
    }

    internal void Reset() { swallowingV = false; swallowingConfiguredKey = 0; }
}
