using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Clippo.Services;

public static class WindowsAppearance
{
    public static bool IsDark { get; private set; }

    public static void Apply(Window? window = null)
    {
        IsDark = ReadDarkMode();
        ResourceDictionary? resources = Application.Current?.Resources;
        if (resources is not null)
        {
            SetBrush(resources, "Ink", IsDark ? "#FFFFFF" : "#1B1B1B");
            SetBrush(resources, "Muted", IsDark ? "#C4C4C7" : "#616161");
            SetBrush(resources, "Accent", IsDark ? "#60CDFF" : "#0067C0");
            SetBrush(resources, "AccentText", IsDark ? "#111111" : "#FFFFFF");
            SetBrush(resources, "Line", IsDark ? "#404145" : "#DDDDDD");
            SetBrush(resources, "PanelBackground", IsDark ? "#232427" : "#F5F5F5");
            SetBrush(resources, "CardBackground", IsDark ? "#2E3035" : "#FFFFFF");
            SetBrush(resources, "InputBackground", IsDark ? "#292A2E" : "#FFFFFF");
            SetBrush(resources, "HoverBackground", IsDark ? "#34353A" : "#EAEAEA");
            SetBrush(resources, "SelectedBackground", IsDark ? "#292A2E" : "#FFFFFF");
            SetBrush(resources, "CardBorder", IsDark ? "#404145" : "#E1E1E1");
            if (SystemParameters.HighContrast) ApplyHighContrast(resources);
        }

        if (window is null) return;
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) ApplyWindowChrome(window);
        else
        {
            window.SourceInitialized -= Window_SourceInitialized;
            window.SourceInitialized += Window_SourceInitialized;
        }
    }

    private static bool ReadDarkMode()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false);
            return key?.GetValue("AppsUseLightTheme") is int useLightTheme && useLightTheme == 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is System.IO.IOException)
        {
            return false;
        }
    }

    private static void ApplyHighContrast(ResourceDictionary resources)
    {
        IsDark = SystemColors.WindowColor.R + SystemColors.WindowColor.G + SystemColors.WindowColor.B < 384;
        foreach (string key in new[] { "PanelBackground", "CardBackground", "InputBackground", "SelectedBackground" })
            SetBrush(resources, key, SystemColors.WindowColor);
        SetBrush(resources, "Ink", SystemColors.WindowTextColor);
        SetBrush(resources, "Muted", SystemColors.WindowTextColor);
        SetBrush(resources, "Line", SystemColors.WindowTextColor);
        SetBrush(resources, "CardBorder", SystemColors.WindowTextColor);
        SetBrush(resources, "Accent", SystemColors.HighlightColor);
        SetBrush(resources, "AccentText", SystemColors.HighlightTextColor);
        SetBrush(resources, "HoverBackground", SystemColors.ControlColor);
    }

    private static void SetBrush(ResourceDictionary resources, string key, string hex)
        => SetBrush(resources, key, (Color)ColorConverter.ConvertFromString(hex));

    private static void SetBrush(ResourceDictionary resources, string key, Color color)
    {
        if (resources[key] is SolidColorBrush { IsFrozen: false } brush) brush.Color = color;
        else
        {
            var replacement = new SolidColorBrush(color);
            resources[key] = replacement;
        }
    }

    private static void Window_SourceInitialized(object? sender, EventArgs e)
    {
        if (sender is not Window window) return;
        window.SourceInitialized -= Window_SourceInitialized;
        ApplyWindowChrome(window);
    }

    private static void ApplyWindowChrome(Window window)
    {
        try
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int dark = IsDark ? 1 : 0;
            // Windows anteriores pueden rechazar estos atributos sin afectar al panel.
            int result = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            if (result < 0) DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
            int roundCorners = 2;
            DwmSetWindowAttribute(handle, 33, ref roundCorners, sizeof(int));
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
            {
                int mica = 2;
                DwmSetWindowAttribute(handle, 38, ref mica, sizeof(int));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is BadImageFormatException)
        {
            // La apariencia DWM es opcional; la interfaz WPF sigue disponible.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
