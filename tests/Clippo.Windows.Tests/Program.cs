using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Clippo.Models;
using Clippo.Services;

var testRoot = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "build", "windows", "tests", "data", Guid.NewGuid().ToString("N")));
Directory.CreateDirectory(testRoot);
var passed = 0;
var tests = new List<(string Name, Action Test)>();

tests.Add(("Encrypted text, image and metadata survive a new store instance", () =>
{
    var path = Path.Combine(testRoot, "roundtrip");
    var store = new ClipboardStore(path);
    var state = new AppState();
    var secret = "Prueba privada áéí " + Guid.NewGuid();
    state.Entries.Add(new ClipboardEntry { Text = secret, Html = "<b>privada</b>", Rtf = "{\\rtf1 privada}", IsFavorite = true, Folder = "Diseño", Tags = new() { "urgente" } });
    state.Entries.Add(new ClipboardEntry { Kind = ClipKind.Image, ImageBytes = new byte[] { 137, 80, 78, 71, 1, 2, 3 }, ImageWidth = 640, ImageHeight = 480 });
    store.Save(state);
    var bytes = File.ReadAllBytes(Path.Combine(path, "history.clippo"));
    Assert(!Encoding.UTF8.GetString(bytes).Contains(secret, StringComparison.Ordinal), "Secret persisted in plaintext");
    var loaded = new ClipboardStore(path).Load();
    Assert(loaded.Entries.Count == 2, "Entry count");
    var text = loaded.Entries.Single(e => e.Kind == ClipKind.Text);
    Assert(text.Text == secret && text.IsFavorite && text.Folder == "Diseño" && text.Tags.Single() == "urgente", "Text metadata");
    Assert(loaded.Entries.Single(e => e.Kind == ClipKind.Image).ImageBytes!.SequenceEqual(new byte[] { 137, 80, 78, 71, 1, 2, 3 }), "Image bytes");
}));

tests.Add(("Recopy deduplicates while preserving edited title, folder, favorite and tags", () =>
{
    var store = new ClipboardStore(Path.Combine(testRoot, "dedup"));
    var state = new AppState();
    store.AddOrUpdate(state, new ClipboardEntry { Text = "contenido", ContentHash = "same", SourceApp = "Notepad" });
    var original = state.Entries.Single();
    original.IsFavorite = true;
    original.Folder = "Personal";
    original.Title = "Nombre mío";
    original.Tags.Add("guardado");
    store.AddOrUpdate(state, new ClipboardEntry { Text = "contenido", ContentHash = "same", SourceApp = "Word", CreatedAt = DateTimeOffset.Now.AddSeconds(1) });
    Assert(state.Entries.Count == 1 && state.Entries[0].Id == original.Id, "Duplicate inserted");
    Assert(original.IsFavorite && original.Folder == "Personal" && original.Title == "Nombre mío" && original.Tags.Single() == "guardado" && original.SourceApp == "Word", "Metadata replaced");
}));

tests.Add(("Retention, capacity and favorite protection apply together", () =>
{
    var store = new ClipboardStore(Path.Combine(testRoot, "pruning"));
    var state = new AppState { Settings = new AppSettings { MaxHistory = 100, RetentionDays = 7 } };
    var favorite = new ClipboardEntry { Text = "Favorito antiguo", IsFavorite = true, CreatedAt = DateTimeOffset.Now.AddYears(-1) };
    state.Entries.Add(favorite);
    state.Entries.Add(new ClipboardEntry { Text = "Caducado", CreatedAt = DateTimeOffset.Now.AddDays(-10) });
    for (var i = 0; i < 110; i++) state.Entries.Add(new ClipboardEntry { Text = "Item " + i, CreatedAt = DateTimeOffset.Now.AddMinutes(-i) });
    store.Prune(state);
    Assert(state.Entries.Count == 101 && state.Entries.Contains(favorite), "Favorite or capacity incorrect");
    Assert(state.Entries.All(e => e.Text != "Caducado") && state.Entries.Any(e => e.Text == "Item 0") && !state.Entries.Any(e => e.Text == "Item 109"), "Retention or ordering incorrect");
}));

tests.Add(("Search ignores accents and case and searches every term and image labels", () =>
{
    var entry = new ClipboardEntry { Text = "Diseño de interfaz", Title = "Reunión", Folder = "Personal", Tags = new() { "mañana" }, SourceApp = "Word" };
    Assert(ClipboardStore.Matches(entry, "DISENO reunion MANANA personal word"), "Accent-insensitive search");
    Assert(!ClipboardStore.Matches(entry, "diseño inexistente"), "Terms must all match");
    Assert(ClipboardStore.Matches(new ClipboardEntry { Kind = ClipKind.Image, ImageWidth = 1920, ImageHeight = 1080 }, "imagen 1920x1080"), "Image dimensions");
}));

tests.Add(("Corruption recovery preserves its good backup during first save", () =>
{
    var path = Path.Combine(testRoot, "recovery");
    var store = new ClipboardStore(path);
    var state = new AppState();
    state.Entries.Add(new ClipboardEntry { Text = "Original" });
    store.Save(state);
    state.Entries.Add(new ClipboardEntry { Text = "Latest" });
    store.Save(state);
    var history = Path.Combine(path, "history.clippo");
    File.WriteAllText(history, "corrupt");
    var recoveredStore = new ClipboardStore(path);
    var recovered = recoveredStore.Load();
    Assert(recoveredStore.LoadWarning is not null && recovered.Entries.Single().Text == "Original", "Backup not restored");
    recoveredStore.Save(recovered);
    File.WriteAllText(history, "corrupt again");
    var secondRecovery = new ClipboardStore(path).Load();
    Assert(secondRecovery.Entries.Single().Text == "Original", "Good backup was overwritten by corrupt main");
}));

tests.Add(("An unreadable existing history blocks all writes and preserves original bytes", () =>
{
    var path = Path.Combine(testRoot, "unreadable");
    Directory.CreateDirectory(path);
    var history = Path.Combine(path, "history.clippo");
    File.WriteAllText(history, "original unreadable data");
    var store = new ClipboardStore(path);
    AssertThrows<InvalidDataException>(() => store.Load());
    AssertThrows<InvalidOperationException>(() => store.Save(new AppState()));
    Assert(File.ReadAllText(history) == "original unreadable data", "Unreadable history overwritten");
}));

tests.Add(("Settings and malformed nullable collections are normalized", () =>
{
    var store = new ClipboardStore(Path.Combine(testRoot, "normalization"));
    var state = new AppState { Settings = new AppSettings { MaxHistory = -1, RetentionDays = 9999 }, Folders = new() { " Diseño ", "diseño", "" } };
    state.Entries.Add(new ClipboardEntry { Text = null!, Tags = new() { "#mañana", "mañana", " ", "#" }, Folder = "Otra" });
    store.Save(state);
    var loaded = store.Load();
    Assert(loaded.Settings.MaxHistory == 100 && loaded.Settings.RetentionDays == 365, "Bounds");
    Assert(loaded.Folders.Count == 2 && loaded.Folders.Contains("Otra"), "Folder normalization");
    Assert(loaded.Entries.Single().Text == "" && loaded.Entries.Single().Tags.SequenceEqual(new[] { "mañana" }), "Entry normalization");
}));

tests.Add(("Fresh storage enables Win+V while preserving native Ctrl+V and portable startup", () =>
{
    var defaults = new ClipboardStore(Path.Combine(testRoot, "defaults")).Load().Settings;
    Assert(defaults.OverrideWinV, "Win+V must open Clippo by default");
    Assert(!defaults.OverrideCtrlV, "Ordinary Ctrl+V must remain native by default");
    Assert(!defaults.StartWithWindows, "Portable startup must remain optional");
}));

tests.Add(("Legacy settings remain identifiable and independent hotkey choices survive restart", () =>
{
    const string legacyJson = "{\"Settings\":{\"CaptureEnabled\":false,\"OverrideCtrlV\":true,\"MaxHistory\":500,\"RetentionDays\":90}}";
    var state = JsonSerializer.Deserialize<AppState>(legacyJson)!;
    Assert(state.Settings.ShortcutSchemaVersion == 0 && state.Settings.OverrideCtrlV && state.Settings.OverrideWinV, "Legacy settings no longer expose the migration marker");
    Assert(!state.Settings.CaptureEnabled && state.Settings.MaxHistory == 500 && state.Settings.RetentionDays == 90, "Loading legacy shortcuts changed unrelated preferences");

    var store = new ClipboardStore(Path.Combine(testRoot, "hotkey-settings"));
    state.Settings.ShortcutSchemaVersion = 1;
    state.Settings.OverrideWinV = false;
    state.Settings.OverrideCtrlV = true;
    store.Save(state);
    var restored = new ClipboardStore(store.DataDirectory).Load();
    Assert(!restored.Settings.OverrideWinV && restored.Settings.OverrideCtrlV && restored.Settings.ShortcutSchemaVersion == 1, "An explicit disabled Win+V preference was lost or mistaken for legacy settings");

    restored.Settings.OverrideWinV = true;
    restored.Settings.OverrideCtrlV = false;
    store.Save(restored);
    var restarted = new ClipboardStore(store.DataDirectory).Load();
    Assert(restarted.Settings.OverrideWinV && !restarted.Settings.OverrideCtrlV && restarted.Settings.ShortcutSchemaVersion == 1, "Win+V and Ctrl+V preferences did not persist independently");
    Assert(!restarted.Settings.CaptureEnabled && restarted.Settings.MaxHistory == 500 && restarted.Settings.RetentionDays == 90, "Shortcut persistence changed unrelated settings");
}));
tests.Add(("Configured shortcut survives encrypted restart", () =>
{
    var store = new ClipboardStore(Path.Combine(testRoot, "configured-shortcut"));
    var state = new AppState();
    state.Settings.ShortcutSchemaVersion = 2;
    state.Settings.Shortcut = "Alt+Shift+V";
    state.Settings.ShortcutEnabled = false;
    store.Save(state);
    var restored = new ClipboardStore(store.DataDirectory).Load().Settings;
    Assert(restored.ShortcutSchemaVersion == 2 && restored.Shortcut == "Alt+Shift+V" && !restored.ShortcutEnabled, "Configured shortcut was lost");
}));

tests.Add(("Unicode 18 emoji and symbols load lazily and filter in Spanish", () =>
{
    Assert(PickerCatalog.Emojis.Count == 3963, "Emoji catalog is incomplete: " + PickerCatalog.Emojis.Count);
    Assert(PickerCatalog.Symbols.Count == 221, "Symbol catalog is incomplete");
    Assert(PickerCatalog.Rows(PickerCatalog.Emojis, "Todos", "sonrisa").SelectMany(row => row.Items).Any(item => item.Glyph == "😀"), "Spanish emoji search failed");
    Assert(PickerCatalog.Groups(PickerCatalog.Emojis).First() == "Todos", "Emoji picker needs an all-categories option");
    Assert(PickerCatalog.Rows(PickerCatalog.Emojis, "Todos", "").Sum(row => row.Items.Count) == PickerCatalog.Emojis.Count, "All emojis view is incomplete");
    var faces = PickerCatalog.Rows(PickerCatalog.Emojis, "Caras y emociones", "").SelectMany(row => row.Items).ToArray();
    Assert(faces.Length > 0 && faces.Length < PickerCatalog.Emojis.Count && faces.All(item => item.Group == "Caras y emociones"), "Emoji category did not filter");
    Assert(PickerCatalog.Rows(PickerCatalog.Symbols, "Flechas", "").SelectMany(row => row.Items).All(item => item.Group == "Flechas"), "Symbol category failed");
    Assert(PickerCatalog.Rows(PickerCatalog.Emojis, null, "").All(row => row.Items.Count <= 5), "Virtualized picker row is too wide");
    var fallback = PickerCatalog.Emojis.Where(item => item.FallbackImage != null).ToArray();
    Assert(fallback.Length == 19, "New emojis without a Windows glyph need color previews");
    Assert(fallback.All(item => File.Exists(Path.Combine(Environment.CurrentDirectory, "src", "Clippo.Windows", "Assets", "EmojiFallback",
        item.FallbackImage!.Split('/').Last()))), "A fallback PNG is missing");
}));

tests.Add(("Wikimedia GIF parser accepts only HTTPS GIF media from Wikimedia", () =>
{
    const string json = "{\"query\":{\"pages\":[{" +
        "\"index\":2,\"title\":\"File:Good.gif\",\"imageinfo\":[{\"mime\":\"image/gif\",\"url\":\"https://upload.wikimedia.org/good.gif\",\"thumburl\":\"https://thumb.wikimedia.org/good.gif\"}]}," +
        "{\"index\":1,\"title\":\"File:Bad.gif\",\"imageinfo\":[{\"mime\":\"image/gif\",\"url\":\"https://example.com/bad.gif\"}]}," +
        "{\"index\":3,\"title\":\"File:Fake.png\",\"imageinfo\":[{\"mime\":\"image/png\",\"url\":\"https://upload.wikimedia.org/fake.png\"}]}]}}";
    using var document = JsonDocument.Parse(json);
    var gifs = WikimediaGifService.Parse(document.RootElement);
    Assert(gifs.Count == 1 && gifs[0].Title == "Good.gif" && gifs[0].PageUrl.StartsWith("https://commons.wikimedia.org/wiki/", StringComparison.Ordinal), "GIF parser accepted an unsafe or non-GIF result");
}));

foreach (var (name, test) in tests)
{
    try { test(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception error) { Console.Error.WriteLine("FAIL " + name + ": " + error); Environment.ExitCode = 1; }
}
Console.WriteLine($"{passed}/{tests.Count} checks passed. Data: {testRoot}");

static void Assert(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static void AssertThrows<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}
