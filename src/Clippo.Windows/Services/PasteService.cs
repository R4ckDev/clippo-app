using System;
using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Clippo.Models;

namespace Clippo.Services;

public static class PasteService
{
    private static readonly string writeMarker = Guid.NewGuid().ToString("N");

    public static async Task<bool> CopyAsync(ClipboardEntry entry, bool plainText = false)
    {
        if (entry.Kind == ClipKind.Image && plainText) return false;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                var data = new DataObject();
                data.SetData(ClipboardMonitor.InternalFormat, writeMarker);
                if (entry.Kind == ClipKind.Image)
                {
                    if (entry.ImageBytes is not { Length: > 0 }) return false;
                    using var input = new MemoryStream(entry.ImageBytes, false);
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = input;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    data.SetImage(bitmap);
                    data.SetData("PNG", new MemoryStream(entry.ImageBytes, false), false);
                }
                else
                {
                    data.SetText(entry.Text ?? "", TextDataFormat.UnicodeText);
                    if (!plainText)
                    {
                        if (!string.IsNullOrEmpty(entry.Html)) data.SetData(DataFormats.Html, entry.Html, false);
                        if (!string.IsNullOrEmpty(entry.Rtf)) data.SetData(DataFormats.Rtf, entry.Rtf, false);
                    }
                }
                Clipboard.SetDataObject(data, true);
                return true;
            }
            catch (ExternalException) { }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is InvalidOperationException || ex is IOException) { return false; }
            await Task.Delay(40 * (attempt + 1));
        }
        return false;
    }

    public static async Task<bool> CopyFileAsync(string filePath, string sourceUrl)
    {
        if (!File.Exists(filePath)) return false;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                var data = new DataObject();
                data.SetData(ClipboardMonitor.InternalFormat, writeMarker);
                var files = new StringCollection { filePath };
                data.SetFileDropList(files);
                data.SetText(sourceUrl, TextDataFormat.UnicodeText);
                Clipboard.SetDataObject(data, true);
                return true;
            }
            catch (ExternalException) { }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidOperationException or IOException) { return false; }
            await Task.Delay(40 * (attempt + 1));
        }
        return false;
    }

    public static async Task<bool> PasteAsync(ClipboardEntry entry, IntPtr target, bool plainText = false)
    {
        if (target == IntPtr.Zero || !NativeMethods.IsWindow(target)) return false;
        // Evita soltar teclas físicas del usuario o convertir Ctrl+Shift en otro atajo.
        for (int attempt = 0; ModifiersPressed(); attempt++)
        {
            if (attempt >= 100) return false;
            await Task.Delay(20);
        }
        if (!await CopyAsync(entry, plainText)) return false;
        return await SendPasteAsync(target);
    }

    public static async Task<bool> PasteCurrentAsync(IntPtr target)
    {
        if (target == IntPtr.Zero || !NativeMethods.IsWindow(target)) return false;
        for (int attempt = 0; ModifiersPressed(); attempt++)
        {
            if (attempt >= 100) return false;
            await Task.Delay(20);
        }
        return await SendPasteAsync(target);
    }

    private static async Task<bool> SendPasteAsync(IntPtr target)
    {
        if (NativeMethods.IsIconic(target)) NativeMethods.ShowWindow(target, 9);
        NativeMethods.SetForegroundWindow(target);
        for (int attempt = 0; attempt < 12 && NativeMethods.GetForegroundWindow() != target; attempt++)
            await Task.Delay(10);
        if (!NativeMethods.IsWindow(target) || NativeMethods.GetForegroundWindow() != target || ModifiersPressed()) return false;

        var keys = new[]
        {
            Key(NativeMethods.VkControl), Key(NativeMethods.VkV),
            Key(NativeMethods.VkV, true), Key(NativeMethods.VkControl, true),
        };
        uint sent = NativeMethods.SendInput((uint)keys.Length, keys, Marshal.SizeOf<NativeMethods.Input>());
        if (sent == keys.Length) return true;
        // Una inserción parcial puede dejar Ctrl lógico presionado; el usuario ya lo soltó.
        if (sent > 0)
        {
            var release = new[] { Key(NativeMethods.VkV, true), Key(NativeMethods.VkControl, true) };
            NativeMethods.SendInput((uint)release.Length, release, Marshal.SizeOf<NativeMethods.Input>());
        }
        return false;
    }

    private static bool ModifiersPressed() => NativeMethods.IsKeyDown(NativeMethods.VkControl)
        || NativeMethods.IsKeyDown(NativeMethods.VkShift) || NativeMethods.IsKeyDown(NativeMethods.VkMenu)
        || NativeMethods.IsKeyDown(NativeMethods.VkLWin) || NativeMethods.IsKeyDown(NativeMethods.VkRWin)
        || NativeMethods.IsKeyDown(NativeMethods.VkV);

    private static NativeMethods.Input Key(int virtualKey, bool up = false) => new()
    {
        Type = NativeMethods.InputKeyboard,
        Data = new NativeMethods.InputUnion
        {
            Keyboard = new NativeMethods.KeyboardInput
            {
                VirtualKey = (ushort)virtualKey,
                Flags = up ? NativeMethods.KeyeventfKeyup : 0,
                ExtraInfo = NativeMethods.OwnInputMarker,
            },
        },
    };
}
