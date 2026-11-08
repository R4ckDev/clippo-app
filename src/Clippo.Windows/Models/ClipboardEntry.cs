using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Clippo.Models;

public enum ClipKind { Text, Link, Image }

public sealed class ClipboardEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ClipKind Kind { get; set; }
    public string Text { get; set; } = "";
    public string Title { get; set; } = "";
    public string Html { get; set; } = "";
    public string Rtf { get; set; } = "";
    public byte[]? ImageBytes { get; set; }
    public string SourceApp { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public string Folder { get; set; } = "";
    public List<string> Tags { get; set; } = new();
    public bool IsFavorite { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset LastUsedAt { get; set; } = DateTimeOffset.Now;
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }

    [JsonIgnore] public string DisplayTitle => !string.IsNullOrWhiteSpace(Title) ? Title : Kind == ClipKind.Image ? "Imagen copiada" : Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Sin título";
    [JsonIgnore] public string Preview => Kind == ClipKind.Image ? $"{ImageWidth} × {ImageHeight} px · PNG" : Text.Replace('\r', ' ').Replace('\n', ' ');
    [JsonIgnore] public string KindLabel => Kind switch { ClipKind.Link => "ENLACE", ClipKind.Image => "IMAGEN", _ => "TEXTO" };
    [JsonIgnore] public string Glyph => Kind switch { ClipKind.Link => "\uE71B", ClipKind.Image => "\uEB9F", _ => "\uE8A5" };
    [JsonIgnore] public string FavoriteGlyph => IsFavorite ? "\uE841" : "\uE718";
    [JsonIgnore] public string TimeLabel => CreatedAt.LocalDateTime.Date == DateTime.Today ? CreatedAt.ToLocalTime().ToString("HH:mm") : CreatedAt.ToLocalTime().ToString("dd MMM");
    [JsonIgnore] public string Metadata => string.Join(" · ", new[] { SourceApp, Folder, string.Join(" ", Tags.Select(t => "#" + t)) }.Where(s => !string.IsNullOrWhiteSpace(s)));
}
