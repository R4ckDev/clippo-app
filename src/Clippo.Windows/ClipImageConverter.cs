using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace Clippo;

public sealed class ClipImageConverter : IValueConverter
{
    private const int MaxThumbnails = 32;
    private static readonly object gate = new();
    private static readonly Dictionary<byte[], LinkedListNode<(byte[] Bytes, BitmapImage Image)>> cache =
        new(ReferenceEqualityComparer.Instance);
    private static readonly LinkedList<(byte[] Bytes, BitmapImage Image)> recent = new();

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not byte[] { Length: > 0 } bytes) return null;
        lock (gate)
        {
            if (cache.TryGetValue(bytes, out var cached))
            {
                recent.Remove(cached);
                recent.AddFirst(cached);
                return cached.Value.Image;
            }
        }
        try
        {
            using var stream = new MemoryStream(bytes, false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 240;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            lock (gate)
            {
                if (cache.TryGetValue(bytes, out var existing)) return existing.Value.Image;
                var node = recent.AddFirst((bytes, image));
                cache.Add(bytes, node);
                if (recent.Count > MaxThumbnails)
                {
                    var oldest = recent.Last!;
                    recent.RemoveLast();
                    cache.Remove(oldest.Value.Bytes);
                }
            }
            return image;
        }
        catch { return null; }
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
