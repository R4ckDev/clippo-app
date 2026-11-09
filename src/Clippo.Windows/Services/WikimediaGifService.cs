using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Clippo.Services;

public sealed class GifResult
{
    public string Title { get; init; } = "";
    public string MediaUrl { get; init; } = "";
    public string ThumbnailUrl { get; init; } = "";
    public string PageUrl { get; init; } = "";
}

public static class WikimediaGifService
{
    private const long MaximumGifBytes = 16L * 1024 * 1024;
    private static readonly HttpClient client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate };
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Clippo/0.1.3 (https://github.com/R4ckDev/clippo-app)");
        return http;
    }

    public static async Task<IReadOnlyList<GifResult>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        query = query.Trim();
        if (query.Length == 0) return Array.Empty<GifResult>();
        if (query.Length > 50) query = query[..50];
        string url = "https://commons.wikimedia.org/w/api.php?action=query&generator=search&gsrnamespace=6&gsrlimit=20" +
            "&gsrsearch=" + Uri.EscapeDataString(query + " filemime:image/gif") +
            "&prop=imageinfo&iiprop=url%7Cmime&iiurlwidth=180&format=json&formatversion=2";
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return Parse(json.RootElement);
    }

    public static IReadOnlyList<GifResult> Parse(JsonElement root)
    {
        if (!root.TryGetProperty("query", out var query) ||
            !query.TryGetProperty("pages", out var pages) || pages.ValueKind != JsonValueKind.Array)
            return Array.Empty<GifResult>();
        var results = new List<(int Index, GifResult Gif)>();
        foreach (var page in pages.EnumerateArray())
        {
            if (!page.TryGetProperty("title", out var titleProperty) ||
                !page.TryGetProperty("imageinfo", out var infos) || infos.ValueKind != JsonValueKind.Array ||
                infos.GetArrayLength() == 0) continue;
            var info = infos[0];
            string title = titleProperty.GetString() ?? "";
            string mime = info.TryGetProperty("mime", out var m) ? m.GetString() ?? "" : "";
            string media = info.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
            string thumb = info.TryGetProperty("thumburl", out var t) ? t.GetString() ?? "" : media;
            if (mime != "image/gif" || !title.StartsWith("File:", StringComparison.Ordinal) ||
                !IsMediaUrl(media) || !IsMediaUrl(thumb)) continue;
            string pageUrl = "https://commons.wikimedia.org/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_'));
            int index = page.TryGetProperty("index", out var idx) && idx.TryGetInt32(out int value) ? value : int.MaxValue;
            results.Add((index, new GifResult
            {
                Title = title[5..].Trim(), MediaUrl = media,
                ThumbnailUrl = thumb, PageUrl = pageUrl
            }));
        }
        return results.OrderBy(result => result.Index).Select(result => result.Gif).ToArray();
    }

    public static async Task<string> DownloadAsync(GifResult gif, CancellationToken cancellationToken)
    {
        if (!IsMediaUrl(gif.MediaUrl)) throw new InvalidDataException("El GIF no proviene de Wikimedia Commons.");
        string folder = Path.Combine(Path.GetTempPath(), "Clippo-GIFs");
        Directory.CreateDirectory(folder);
        PruneTemporaryFiles(folder);
        string file = Path.Combine(folder, "clippo-" + Guid.NewGuid().ToString("N") + ".gif");
        try
        {
            using var response = await client.GetAsync(gif.MediaUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > MaximumGifBytes)
                throw new InvalidDataException("El GIF supera 16 MB.");
            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += read;
                if (total > MaximumGifBytes) throw new InvalidDataException("El GIF supera 16 MB.");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
            await output.FlushAsync(cancellationToken);
            if (total < 6) throw new InvalidDataException("GIF vacío.");
            output.Close();
            await using var verify = File.OpenRead(file);
            var signature = new byte[6];
            await verify.ReadExactlyAsync(signature, cancellationToken);
            if (System.Text.Encoding.ASCII.GetString(signature) is not ("GIF87a" or "GIF89a"))
                throw new InvalidDataException("El archivo recibido no es un GIF.");
            return file;
        }
        catch
        {
            if (File.Exists(file)) File.Delete(file);
            throw;
        }
    }

    private static bool IsMediaUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
        (uri.Host.Equals("upload.wikimedia.org", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.Equals("thumb.wikimedia.org", StringComparison.OrdinalIgnoreCase));

    private static void PruneTemporaryFiles(string folder)
    {
        const long maximumCacheBytes = 128L * 1024 * 1024;
        var files = Directory.EnumerateFiles(folder, "clippo-*.gif")
            .Where(path => Path.GetFileName(path).Length == 43)
            .Select(path => new FileInfo(path))
            .Where(file => file.Exists)
            .OrderBy(file => file.LastWriteTimeUtc)
            .ToArray();
        long total = files.Sum(file => file.Length);
        foreach (var file in files)
        {
            bool expired = file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7);
            bool overLimit = total > maximumCacheBytes && file.LastWriteTimeUtc < DateTime.UtcNow.AddMinutes(-5);
            if (!expired && !overLimit) continue;
            try { long length = file.Length; file.Delete(); total -= length; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
