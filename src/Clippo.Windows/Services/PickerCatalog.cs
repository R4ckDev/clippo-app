using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Clippo.Services;

public sealed class PickerItem
{
    public string Glyph { get; init; } = "";
    public string? FallbackImage { get; init; }
    public string Group { get; init; } = "";
    public string Name { get; init; } = "";
    public string EnglishName { get; init; } = "";
    public string Keywords { get; init; } = "";
}

public sealed class PickerRow
{
    public IReadOnlyList<PickerItem> Items { get; init; } = Array.Empty<PickerItem>();
}

public static class PickerCatalog
{
    private static readonly HashSet<int> fallbackEmoji = new()
    {
        0x1FAEB, 0x1FAF9, 0x1FAFA, 0x1FACC, 0x1FADD,
        0x1F6D9, 0x1FA8B, 0x1FA8C, 0x1FA8D,
    };
    private static readonly Lazy<IReadOnlyList<PickerItem>> emojis = new(() => Load("emoji-18.tsv"));
    private static readonly Lazy<IReadOnlyList<PickerItem>> symbols = new(() => Load("symbols.tsv"));
    public static IReadOnlyList<PickerItem> Emojis => emojis.Value;
    public static IReadOnlyList<PickerItem> Symbols => symbols.Value;

    public static IReadOnlyList<string> Groups(IReadOnlyList<PickerItem> items) =>
        new[] { "Todas las categorías" }.Concat(items.Select(item => item.Group).Distinct()).ToArray();

    public static IReadOnlyList<PickerRow> Rows(IReadOnlyList<PickerItem> items, string? group, string? query)
    {
        var visible = items.Where(item =>
            (string.IsNullOrEmpty(group) || group == "Todas las categorías" || item.Group == group) &&
            (string.IsNullOrWhiteSpace(query) || Matches(item, query))).ToArray();
        var rows = new List<PickerRow>((visible.Length + 6) / 7);
        for (int i = 0; i < visible.Length; i += 7)
            rows.Add(new PickerRow { Items = visible.Skip(i).Take(7).ToArray() });
        return rows;
    }

    private static bool Matches(PickerItem item, string query)
    {
        string haystack = string.Join(' ', item.Glyph, item.Group, item.Name, item.EnglishName, item.Keywords);
        return query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(term => CultureInfo.InvariantCulture.CompareInfo.IndexOf(haystack, term,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
    }

    private static IReadOnlyList<PickerItem> Load(string file)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Clippo.Assets." + file)
            ?? throw new InvalidDataException("No se encontró el catálogo " + file);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var items = new List<PickerItem>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith("# ", StringComparison.Ordinal)) continue;
            string[] fields = line.Split('\t');
            if (fields.Length != 5 || fields[0].Length == 0) continue;
            items.Add(new PickerItem
            {
                Glyph = fields[0], FallbackImage = file == "emoji-18.tsv" ? FallbackFor(fields[0]) : null,
                Group = fields[1], Name = fields[2],
                EnglishName = fields[3], Keywords = fields[4]
            });
        }
        return items;
    }

    private static string? FallbackFor(string glyph)
    {
        var runes = glyph.EnumerateRunes().ToArray();
        if (runes.Length == 0 || !fallbackEmoji.Contains(runes[0].Value)) return null;
        string name = "emoji_u" + string.Join("_", runes.Select(rune => rune.Value.ToString("x"))) + ".png";
        return "pack://application:,,,/Assets/EmojiFallback/" + name;
    }
}
