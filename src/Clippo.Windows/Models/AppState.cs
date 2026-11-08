using System.Collections.Generic;

namespace Clippo.Models;

public sealed class AppSettings
{
    public bool CaptureEnabled { get; set; } = true;
    public bool OverrideCtrlV { get; set; }
    public bool OverrideWinV { get; set; } = true;
    public int ShortcutSchemaVersion { get; set; }
    public bool ShortcutEnabled { get; set; } = true;
    public string Shortcut { get; set; } = "Win+V";
    public bool StartWithWindows { get; set; }
    public int MaxHistory { get; set; } = 1000;
    public int RetentionDays { get; set; } = 30;
}

public sealed class AppState
{
    public List<ClipboardEntry> Entries { get; set; } = new();
    public List<string> Folders { get; set; } = new() { "Trabajo", "Personal", "Ideas" };
    public AppSettings Settings { get; set; } = new();
}
