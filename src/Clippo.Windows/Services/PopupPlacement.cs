using System;

namespace Clippo.Services;

// All coordinates are physical screen pixels, including negative monitor origins.
internal static class PopupPlacement
{
    internal static (int X, int Y) Calculate(int cursorX, int cursorY,
        int left, int top, int right, int bottom, int width, int height)
    {
        const int gap = 10;
        const int margin = 8;
        int x = cursorX + gap;
        int y = cursorY + gap;
        if (x + width > right - margin) x = cursorX - width - gap;
        if (y + height > bottom - margin) y = cursorY - height - gap;
        x = Math.Clamp(x, left + margin, Math.Max(left + margin, right - width - margin));
        y = Math.Clamp(y, top + margin, Math.Max(top + margin, bottom - height - margin));
        return (x, y);
    }
}
