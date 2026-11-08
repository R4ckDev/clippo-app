using System;

namespace Clippo.Services;

internal readonly record struct HotkeyModifiers(bool Control, bool Shift, bool Alt, bool LeftWindows, bool RightWindows)
{
    internal bool Windows => LeftWindows || RightWindows;
}

internal enum HotkeyAction { None, OpenPanel, PasteCurrent }

internal readonly record struct HotkeyDecision(bool Handled, HotkeyAction Action, IntPtr Target, bool MaskStartMenu);

// Solo decide sobre la V del atajo. Las teclas modificadoras siempre llegan a Windows,
// incluida su liberación, para que un atajo consumido nunca deje Win o Ctrl atascado.
internal sealed class HotkeyPolicy
{
    private bool swallowingV;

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

    internal void Reset() => swallowingV = false;
}
