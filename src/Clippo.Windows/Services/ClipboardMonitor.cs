using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Clippo.Models;

namespace Clippo.Services;

public sealed class ClipboardMonitor : IDisposable
{
    internal const string InternalFormat = "Clippo.Internal.ClipboardWrite";
    private const int MaxTextBytes = 1024 * 1024;
    private const int MaxImageBytes = 10 * 1024 * 1024;
    private const long MaxImagePixels = 30_000_000;
    private readonly IntPtr hwnd;
    private readonly HwndSource source;
    private readonly Dispatcher dispatcher;
    private bool disposed;
    private uint pendingSequence;

    public bool Enabled { get; set; } = true;
    public static DateTimeOffset SuppressCaptureUntil { get; set; }
    public event Action<ClipboardEntry>? EntryCaptured;
    public event Action<string>? Error;

    public ClipboardMonitor(IntPtr hwnd)
    {
        this.hwnd = hwnd;
        source = HwndSource.FromHwnd(hwnd) ?? throw new ArgumentException("La ventana del portapapeles no existe.", nameof(hwnd));
        dispatcher = source.Dispatcher;
        source.AddHook(WindowProc);
        if (!NativeMethods.AddClipboardFormatListener(hwnd))
        {
            source.RemoveHook(WindowProc);
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "No se pudo escuchar el portapapeles.");
        }
    }

    private IntPtr WindowProc(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WmClipboardUpdate && Enabled && !disposed && DateTimeOffset.Now >= SuppressCaptureUntil)
        {
            uint sequence = NativeMethods.GetClipboardSequenceNumber();
            pendingSequence = sequence;
            string sourceApp = GetSourceApp();
            dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _ = CaptureAsync(sequence, sourceApp)));
        }
        return IntPtr.Zero;
    }

    private async Task CaptureAsync(uint sequence, string sourceApp)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            if (disposed || !Enabled || sequence != pendingSequence || sequence != NativeMethods.GetClipboardSequenceNumber()) return;
            try
            {
                IDataObject? data = Clipboard.GetDataObject();
                if (data is null || ShouldExclude(data)) return;
                ClipboardEntry? entry = ReadEntry(data);
                if (entry is null) return;
                entry.SourceApp = sourceApp;
                entry.ContentHash = ComputeHash(entry);
                if (Enabled && !disposed && sequence == NativeMethods.GetClipboardSequenceNumber()) EntryCaptured?.Invoke(entry);
                return;
            }
            catch (Exception ex) when (ex is ExternalException || ex is InvalidOperationException || ex is System.Runtime.InteropServices.COMException)
            {
                if (attempt < 5) await Task.Delay(40 * (attempt + 1));
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is ArgumentException || ex is IOException || ex is System.IO.FileFormatException)
            {
                Error?.Invoke("Este contenido del portapapeles no se pudo leer.");
                return;
            }
            catch (Exception)
            {
                Error?.Invoke("No se pudo guardar el contenido copiado.");
                return;
            }
        }
    }

    private static bool ShouldExclude(IDataObject data)
    {
        string[] ignoredFormats =
        {
            InternalFormat,
            "ExcludeClipboardContentFromMonitorProcessing",
            "Clipboard Viewer Ignore",
            "application/x-keepassxc/clipboard-owner",
            "application/x-kde-passwordManagerHint",
            "org.nspasteboard.ConcealedType",
        };
        foreach (string format in ignoredFormats)
            if (data.GetDataPresent(format, false)) return true;
        if (data.GetDataPresent("CanIncludeInClipboardHistory", false))
        {
            object? value = data.GetData("CanIncludeInClipboardHistory", false);
            if (value is int integer && integer == 0) return true;
            if (value is uint unsigned && unsigned == 0) return true;
            if (value is byte[] bytes && bytes.Length >= 4 && BitConverter.ToUInt32(bytes, 0) == 0) return true;
            if (value is Stream stream)
            {
                long original = stream.CanSeek ? stream.Position : 0;
                try
                {
                    if (stream.CanSeek) stream.Position = 0;
                    byte[] buffer = new byte[4];
                    if (stream.Read(buffer, 0, 4) == 4 && BitConverter.ToUInt32(buffer, 0) == 0) return true;
                }
                finally { if (stream.CanSeek) stream.Position = original; }
            }
        }
        return false;
    }

    private static ClipboardEntry? ReadEntry(IDataObject data)
    {
        string text = ReadText(data, DataFormats.UnicodeText);
        if (string.IsNullOrEmpty(text)) text = ReadText(data, DataFormats.Text);
        if (!string.IsNullOrEmpty(text))
        {
            if (Encoding.UTF8.GetByteCount(text) > MaxTextBytes) return null;
            string trimmed = text.Trim();
            bool link = Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
            return new ClipboardEntry
            {
                Kind = link ? ClipKind.Link : ClipKind.Text,
                Text = text,
                Html = ReadText(data, DataFormats.Html),
                Rtf = ReadText(data, DataFormats.Rtf),
            };
        }

        BitmapSource? bitmap = null;
        if (data.GetDataPresent("PNG", false) && data.GetData("PNG", false) is Stream pngStream)
        {
            if (pngStream.CanSeek && pngStream.Length > MaxImageBytes) return null;
            using var copy = new MemoryStream();
            byte[] buffer = new byte[8192];
            int count;
            if (pngStream.CanSeek) pngStream.Position = 0;
            while ((count = pngStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (copy.Length + count > MaxImageBytes) return null;
                copy.Write(buffer, 0, count);
            }
            byte[] pngBytes = copy.ToArray();
            if (pngBytes.Length < 24 || pngBytes[0] != 137 || pngBytes[1] != 80 || pngBytes[2] != 78 || pngBytes[3] != 71) return null;
            uint width = BinaryPrimitives.ReadUInt32BigEndian(pngBytes.AsSpan(16, 4));
            uint height = BinaryPrimitives.ReadUInt32BigEndian(pngBytes.AsSpan(20, 4));
            if (width == 0 || height == 0 || width > MaxImagePixels || height > MaxImagePixels || (long)width * height > MaxImagePixels) return null;
            copy.Position = 0;
            BitmapDecoder decoder = BitmapDecoder.Create(copy, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            bitmap = decoder.Frames[0];
        }
        if (bitmap is null && data.GetDataPresent(DataFormats.Bitmap)) bitmap = data.GetData(DataFormats.Bitmap) as BitmapSource;
        if (bitmap is null || bitmap.PixelWidth <= 0 || bitmap.PixelHeight <= 0 || (long)bitmap.PixelWidth * bitmap.PixelHeight > MaxImagePixels) return null;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        if (output.Length > MaxImageBytes) return null;
        return new ClipboardEntry
        {
            Kind = ClipKind.Image,
            ImageBytes = output.ToArray(),
            ImageWidth = bitmap.PixelWidth,
            ImageHeight = bitmap.PixelHeight,
        };
    }

    private static string ReadText(IDataObject data, string format)
    {
        if (!data.GetDataPresent(format)) return "";
        string value = data.GetData(format) as string ?? "";
        return value.Length <= MaxTextBytes && Encoding.UTF8.GetByteCount(value) <= MaxTextBytes ? value : "";
    }

    public static string ComputeHash(ClipboardEntry entry)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(new[] { (byte)entry.Kind });
        foreach (string value in new[] { entry.Text, entry.Html, entry.Rtf })
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
            hash.AppendData(BitConverter.GetBytes(bytes.Length));
            hash.AppendData(bytes);
        }
        if (entry.ImageBytes is not null) hash.AppendData(entry.ImageBytes);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string GetSourceApp()
    {
        try
        {
            IntPtr owner = NativeMethods.GetClipboardOwner();
            if (owner == IntPtr.Zero) owner = NativeMethods.GetForegroundWindow();
            NativeMethods.GetWindowThreadProcessId(owner, out uint processId);
            if (processId == 0) return "";
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch { return ""; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        NativeMethods.RemoveClipboardFormatListener(hwnd);
        source.RemoveHook(WindowProc);
    }
}
