using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Clippo.Models;
using Clippo.Services;

internal static class Program
{
    private static int failures;
    private static int passed;
    private static readonly List<ClipboardEntry> Captured = new();
    private static readonly List<string> Errors = new();
    private static readonly string Sample = "Clippo integración " + Guid.NewGuid().ToString("N");

    [STAThread]
    private static int Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        app.Startup += async (_, _) =>
        {
            try { await RunAsync(); }
            catch (Exception error) { failures++; Console.Error.WriteLine("FAIL Setup: " + error.GetType().Name + ": " + error.Message); }
            finally { app.Shutdown(failures == 0 ? 0 : 1); }
        };
        app.Run();
        Console.WriteLine($"{passed} checks passed; {failures} failed.");
        return failures == 0 ? 0 : 1;
    }

    private static async Task RunAsync()
    {
        // Se retiene el objeto original únicamente en memoria; nunca se imprime ni se persiste.
        IDataObject? originalClipboard = await ReadClipboard(() => Clipboard.GetDataObject());
        IntPtr originalForeground = NativeMethods.GetForegroundWindow();
        Window? target = null;
        ClipboardMonitor? monitor = null;
        try
        {
            var textbox = new TextBox { Margin = new Thickness(20), AcceptsReturn = true, FontSize = 16, Text = "" };
            target = new Window
            {
                Title = "Clippo — pruebas de integración",
                Width = 580, Height = 220,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = textbox,
            };
            target.Show();
            target.Activate();
            textbox.Focus();
            var hwnd = new WindowInteropHelper(target).Handle;
            // Los ejecutores pueden heredar STARTF_USESHOWWINDOW=SW_HIDE; esta segunda llamada muestra la ventana de QA.
            NativeMethods.ShowWindow(hwnd, 5);
            target.Activate();
            textbox.Focus();

            SetText(Sample + " before monitor");
            await Task.Delay(200);
            monitor = new ClipboardMonitor(hwnd);
            monitor.EntryCaptured += entry => Captured.Add(entry);
            monitor.Error += message => Errors.Add(message);

            await Check("Listener does not import the preexisting clipboard", async () =>
            {
                await Task.Delay(300);
                Assert(Captured.Count == 0, "Captured clipboard that existed before registration");
            });

            await Check("A changed text clipboard is captured with a content hash", async () =>
            {
                int count = Captured.Count;
                SetText(Sample);
                await WaitFor(() => Captured.Count > count);
                Assert(Captured.Skip(count).All(entry => entry.Text == Sample && entry.Kind == ClipKind.Text && entry.ContentHash.Length == 64), "Incorrect text capture");
            });

            await Check("Links and rich clipboard formats are preserved by capture", async () =>
            {
                int count = Captured.Count;
                var data = RichData("https://example.com/clippo-integration");
                Clipboard.SetDataObject(data, true);
                await WaitFor(() => Captured.Count > count);
                var entry = Captured[^1];
                Assert(entry.Kind == ClipKind.Link && entry.Html == Html && entry.Rtf == Rtf, "Missing rich text or link type");
            });

            foreach (string format in new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "application/x-keepassxc/clipboard-owner", "Clipboard Viewer Ignore" })
            {
                await Check("Protected format is excluded: " + format, async () =>
                {
                    int count = Captured.Count;
                    var data = new DataObject();
                    data.SetText(Sample + " protected " + format);
                    data.SetData(format, new MemoryStream(new byte[4]), false);
                    Clipboard.SetDataObject(data, true);
                    await Task.Delay(250);
                    Assert(Captured.Count == count, "Protected content entered history");
                });
            }

            await Check("An explicit allow-history value remains capturable", async () =>
            {
                int count = Captured.Count;
                var data = new DataObject();
                data.SetText(Sample + " allowed");
                data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(1)), false);
                Clipboard.SetDataObject(data, true);
                await WaitFor(() => Captured.Count > count);
            });

            await Check("Paused capture does not import changes or replay them on resume", async () =>
            {
                int count = Captured.Count;
                monitor.Enabled = false;
                SetText(Sample + " paused");
                await Task.Delay(200);
                monitor.Enabled = true;
                await Task.Delay(200);
                Assert(Captured.Count == count, "Paused content captured");
                SetText(Sample + " resumed");
                await WaitFor(() => Captured.Count > count);
            });

            byte[] png = CreatePng();
            await Check("PNG capture records image pixels and dimensions", async () =>
            {
                int count = Captured.Count;
                var data = new DataObject();
                data.SetData("PNG", new MemoryStream(png, false), false);
                Clipboard.SetDataObject(data, true);
                await WaitFor(() => Captured.Count > count);
                var entry = Captured[^1];
                Assert(entry.Kind == ClipKind.Image && entry.ImageWidth == 2 && entry.ImageHeight == 2 && entry.ImageBytes is { Length: > 0 }, "Incorrect PNG capture");
                Assert(ReadPixels(entry.ImageBytes!).SequenceEqual(ReadPixels(png)), "Pixels changed on capture");
            });

            await Check("Bitmap clipboard capture works without PNG data", async () =>
            {
                int count = Captured.Count;
                var data = new DataObject();
                data.SetImage(Decode(png));
                Clipboard.SetDataObject(data, true);
                await WaitFor(() => Captured.Count > count);
                Assert(Captured[^1].Kind == ClipKind.Image && Captured[^1].ImageWidth == 2, "Bitmap capture failed");
            });

            var rich = new ClipboardEntry { Text = Sample + " rich copy", Html = Html, Rtf = Rtf };
            await Check("Rich copy preserves formats and the monitor ignores its own marker", async () =>
            {
                int count = Captured.Count;
                Assert(await PasteService.CopyAsync(rich), "Copy returned failure");
                await ReadClipboard(() =>
                {
                    var data = Clipboard.GetDataObject()!;
                    Assert((string)data.GetData(DataFormats.UnicodeText) == rich.Text, "Copied text differs");
                    Assert((string)data.GetData(DataFormats.Html) == Html && (string)data.GetData(DataFormats.Rtf) == Rtf, "Rich formats lost");
                    return true;
                });
                await Task.Delay(250);
                Assert(Captured.Count == count, "Self-copy created a history entry");
            });

            await Check("Plain text copy strips HTML and RTF", async () =>
            {
                Assert(await PasteService.CopyAsync(rich, true), "Plain copy returned failure");
                await ReadClipboard(() =>
                {
                    var data = Clipboard.GetDataObject()!;
                    Assert((string)data.GetData(DataFormats.UnicodeText) == rich.Text, "Plain text differs");
                    Assert(!data.GetDataPresent(DataFormats.Html, false) && !data.GetDataPresent(DataFormats.Rtf, false), "Rich formats remained");
                    return true;
                });
            });

            var image = new ClipboardEntry { Kind = ClipKind.Image, ImageBytes = png, ImageWidth = 2, ImageHeight = 2 };
            await Check("Image copy exposes PNG and a native bitmap without recapturing", async () =>
            {
                int count = Captured.Count;
                Assert(await PasteService.CopyAsync(image), "Image copy returned failure");
                Assert(await ReadClipboard(() => Clipboard.GetDataObject()!.GetDataPresent("PNG", false) && Clipboard.ContainsImage()), "Missing image formats");
                var bitmap = await ReadClipboard(() => Clipboard.GetImage());
                Assert(bitmap != null && bitmap.PixelWidth == 2 && bitmap.PixelHeight == 2, "Copied dimensions differ");
                Assert(!await PasteService.CopyAsync(image, true), "Plain image copy should fail explicitly");
                await Task.Delay(250);
                Assert(Captured.Count == count, "Self-image created a history entry");
            });

            await Check("GIF file copy exposes an animated file and source URL without recapture", async () =>
            {
                string file = Path.Combine(Path.GetTempPath(), "clippo-integration-" + Guid.NewGuid().ToString("N") + ".gif");
                const string url = "https://upload.wikimedia.org/example.gif";
                try
                {
                    await File.WriteAllBytesAsync(file, new byte[] { 71, 73, 70, 56, 57, 97, 1, 0 });
                    int count = Captured.Count;
                    Assert(await PasteService.CopyFileAsync(file, url), "GIF file copy failed");
                    var files = await ReadClipboard(() => Clipboard.GetFileDropList());
                    Assert(files.Count == 1 && files[0] == file && Clipboard.GetText() == url, "GIF file or URL is missing");
                    await Task.Delay(250);
                    Assert(Captured.Count == count, "Self-copied GIF entered history");
                }
                finally { if (File.Exists(file)) File.Delete(file); }
            });

            await Check("Invalid paste targets fail without replacing the current clipboard", async () =>
            {
                await PasteService.CopyAsync(rich);
                Assert(!await PasteService.PasteAsync(new ClipboardEntry { Text = "must not overwrite" }, IntPtr.Zero), "Invalid target accepted");
                Assert(!await PasteService.PasteCurrentAsync(IntPtr.Zero), "Invalid direct target accepted");
                Assert(await ReadClipboard(() => Clipboard.GetText()) == rich.Text, "Invalid paste replaced clipboard");
            });

            if (Environment.GetCommandLineArgs().Contains("--wait-for-activation"))
            {
                Console.WriteLine($"READY: hwnd=0x{hwnd.ToInt64():X}; click the integration test textbox to run paste checks.");
                for (int attempt = 0; attempt < 450 && NativeMethods.GetForegroundWindow() != hwnd; attempt++) await Task.Delay(100);
                Console.WriteLine("FOCUS: targetForeground=" + (NativeMethods.GetForegroundWindow() == hwnd));
            }

            await Check("PasteAsync sends Ctrl+V only to the dedicated target textbox", async () =>
            {
                textbox.Text = "";
                target.Activate();
                textbox.Focus();
                Keyboard.Focus(textbox);
                await Task.Delay(120);
                var entry = new ClipboardEntry { Text = Sample + " target paste" };
                Assert(await PasteService.PasteAsync(entry, hwnd, true), "Paste returned failure; " + PasteDiagnostics(hwnd));
                await WaitFor(() => textbox.Text == entry.Text);
                Assert(!NativeMethods.IsKeyDown(NativeMethods.VkControl), "Ctrl remained pressed");
            });

            await Check("PasteCurrentAsync pastes an excluded current item without importing it", async () =>
            {
                int count = Captured.Count;
                var data = new DataObject();
                string value = Sample + " direct protected paste";
                data.SetText(value);
                data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]), false);
                Clipboard.SetDataObject(data, true);
                await Task.Delay(200);
                textbox.Text = "";
                target.Activate();
                textbox.Focus();
                Keyboard.Focus(textbox);
                await Task.Delay(100);
                Assert(await PasteService.PasteCurrentAsync(hwnd), "Direct paste returned failure; " + PasteDiagnostics(hwnd));
                await WaitFor(() => textbox.Text == value);
                Assert(Captured.Count == count, "Direct paste imported protected content");
            });

            await Check("Injected keystrokes bypass the keyboard policy and cannot recurse", () =>
            {
                int evaluations = 0;
                using var keyboard = new KeyboardService(() => { evaluations++; return true; }, _ => false);
                var method = typeof(KeyboardService).GetMethod("HandleKeyboard", BindingFlags.NonPublic | BindingFlags.Instance)!;
                var hookData = new NativeMethods.KeyboardHookData { VirtualKey = NativeMethods.VkV, Flags = NativeMethods.LlkhfInjected };
                IntPtr memory = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.KeyboardHookData>());
                try
                {
                    Marshal.StructureToPtr(hookData, memory, false);
                    method.Invoke(keyboard, new object[] { 0, new IntPtr(NativeMethods.WmKeyDown), memory });
                    Assert(evaluations == 0, "Injected Ctrl+V reached interception policy");
                }
                finally { Marshal.FreeHGlobal(memory); }
                return Task.CompletedTask;
            });

            Assert(Errors.Count == 0, "Clipboard monitor reported an unexpected error");
        }
        finally
        {
            monitor?.Dispose();
            try
            {
                await ReadClipboard(() =>
                {
                    if (originalClipboard is not null) Clipboard.SetDataObject(originalClipboard, true);
                    else Clipboard.Clear();
                    return true;
                });
            }
            catch (Exception error)
            {
                failures++;
                Console.Error.WriteLine("FAIL Restoring original clipboard: " + error.GetType().Name);
            }
            target?.Close();
            if (originalForeground != IntPtr.Zero && NativeMethods.IsWindow(originalForeground)) NativeMethods.SetForegroundWindow(originalForeground);
        }
    }

    private const string Html = "<html><body><!--StartFragment--><b>Clippo integration</b><!--EndFragment--></body></html>";
    private const string Rtf = "{\\rtf1\\ansi Clippo \\b integration\\b0}";

    private static DataObject RichData(string value)
    {
        var data = new DataObject();
        data.SetText(value);
        data.SetData(DataFormats.Html, Html, false);
        data.SetData(DataFormats.Rtf, Rtf, false);
        return data;
    }

    private static void SetText(string text)
    {
        var data = new DataObject();
        data.SetText(text);
        Clipboard.SetDataObject(data, true);
    }

    private static byte[] CreatePng()
    {
        byte[] pixels = { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 255 };
        var bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, pixels, 8);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static BitmapSource Decode(byte[] png)
    {
        using var stream = new MemoryStream(png, false);
        return BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
    }

    private static byte[] ReadPixels(byte[] png)
    {
        var bitmap = new FormatConvertedBitmap(Decode(png), PixelFormats.Bgra32, null, 0);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        return pixels;
    }

    private static async Task Check(string name, Func<Task> test)
    {
        try { await test(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception error)
        {
            failures++;
            Console.Error.WriteLine("FAIL " + name + ": " + error.GetType().Name + ": " + error.Message);
        }
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 50; attempt++)
        {
            if (condition()) return;
            await Task.Delay(30);
        }
        throw new Exception("Expected UI or clipboard change did not arrive within 1500 ms");
    }

    private static async Task<T> ReadClipboard<T>(Func<T> action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return action(); }
            catch (ExternalException) when (attempt < 8) { await Task.Delay(40 * (attempt + 1)); }
        }
    }

    private static void Assert(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    private static string PasteDiagnostics(IntPtr expectedWindow) =>
        "targetForeground=" + (NativeMethods.GetForegroundWindow() == expectedWindow) +
        "; targetValid=" + NativeMethods.IsWindow(expectedWindow) +
        "; modifiers=" + string.Join(",", new[] { NativeMethods.VkControl, NativeMethods.VkShift, NativeMethods.VkMenu, NativeMethods.VkLWin, NativeMethods.VkRWin, NativeMethods.VkV }.Where(NativeMethods.IsKeyDown));
}
