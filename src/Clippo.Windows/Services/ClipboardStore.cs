using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Clippo.Models;

namespace Clippo.Services;

public sealed class ClipboardStore
{
    private const long MaxHistoryBytes = 200L * 1024 * 1024;
    private const long MaxFileBytes = 512L * 1024 * 1024;
    private static readonly byte[] Header = Encoding.ASCII.GetBytes("CLIPPO01");
    private readonly object gate = new();
    private readonly string historyPath;
    private readonly string backupPath;
    private bool loadedFromBackup;
    private bool unreadableHistory;

    public ClipboardStore(string? directory = null)
    {
        DataDirectory = Path.GetFullPath(directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clippo"));
        historyPath = Path.Combine(DataDirectory, "history.clippo");
        backupPath = Path.Combine(DataDirectory, "history.backup.clippo");
    }

    public string DataDirectory { get; }
    public string? LoadWarning { get; private set; }

    public AppState Load()
    {
        lock (gate)
        {
            LoadWarning = null;
            loadedFromBackup = false;
            var hasHistory = File.Exists(historyPath);
            var hasBackup = File.Exists(backupPath);
            if (!hasHistory && !hasBackup) return new AppState();

            if (hasHistory && TryRead(historyPath, out var state)) return Prepare(state!);
            if (hasBackup && TryRead(backupPath, out state))
            {
                loadedFromBackup = true;
                LoadWarning = "Se recuperó la copia de seguridad del historial. Es posible que falten los últimos cambios.";
                return Prepare(state!);
            }

            unreadableHistory = true;
            throw new InvalidDataException("No se pudo abrir el historial cifrado de Clippo. Los archivos originales se conservaron; la captura debe permanecer pausada para no sobrescribirlos.");
        }
    }

    public void Save(AppState state)
    {
        lock (gate)
        {
            if (unreadableHistory) throw new InvalidOperationException("El historial no se guardó porque existe una copia que no se puede descifrar. Los archivos originales se conservaron.");
            Normalize(state);
            Prune(state);
            Directory.CreateDirectory(DataDirectory);
            var json = JsonSerializer.SerializeToUtf8Bytes(state);
            byte[] encrypted;
            try { encrypted = Dpapi.Protect(json); }
            finally { CryptographicOperations.ZeroMemory(json); }
            if (encrypted.LongLength + Header.Length > MaxFileBytes)
                throw new IOException("El historial supera el tamaño máximo de 512 MB. Elimina algunos elementos grandes para poder guardarlo.");

            var temporaryPath = Path.Combine(DataDirectory, "history." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
                {
                    stream.Write(Header);
                    stream.Write(encrypted);
                    stream.Flush(true);
                }

                if (File.Exists(historyPath))
                    // Una recuperación nunca debe convertir el archivo dañado en la nueva copia de seguridad.
                    File.Replace(temporaryPath, historyPath, loadedFromBackup ? null : backupPath, true);
                else
                    File.Move(temporaryPath, historyPath);
                loadedFromBackup = false;
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }
    }

    public void AddOrUpdate(AppState state, ClipboardEntry entry)
    {
        Normalize(state);
        NormalizeEntry(entry);
        if (string.IsNullOrEmpty(entry.ContentHash)) entry.ContentHash = FallbackHash(entry);
        var existing = state.Entries.FirstOrDefault(item => string.Equals(item.ContentHash, entry.ContentHash, StringComparison.Ordinal));
        if (existing is not null)
        {
            existing.LastUsedAt = entry.LastUsedAt;
            existing.CreatedAt = entry.CreatedAt;
            if (!string.IsNullOrWhiteSpace(entry.SourceApp)) existing.SourceApp = entry.SourceApp;
            state.Entries.Remove(existing);
            state.Entries.Insert(0, existing);
        }
        else state.Entries.Insert(0, entry);
        Prune(state);
    }

    public void Prune(AppState state)
    {
        Normalize(state);
        var cutoff = DateTimeOffset.Now.AddDays(-state.Settings.RetentionDays);
        state.Entries.RemoveAll(entry => !entry.IsFavorite && entry.CreatedAt < cutoff);
        var ordered = state.Entries.OrderByDescending(entry => entry.CreatedAt).ToList();
        var ordinary = 0;
        long ordinaryBytes = 0;
        var retained = new List<ClipboardEntry>();
        foreach (var entry in ordered)
        {
            if (entry.IsFavorite) { retained.Add(entry); continue; }
            var entryBytes = EstimateBytes(entry);
            if (ordinary >= state.Settings.MaxHistory || ordinaryBytes + entryBytes > MaxHistoryBytes) continue;
            ordinary++;
            ordinaryBytes += entryBytes;
            retained.Add(entry);
        }
        state.Entries = retained;
    }

    public static bool Matches(ClipboardEntry entry, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var haystack = string.Join("\n", new[] { entry.Text, entry.Title, entry.Folder, entry.SourceApp, string.Join(" ", entry.Tags ?? new()), entry.KindLabel, entry.Kind == ClipKind.Image ? $"imagen png {entry.ImageWidth} {entry.ImageHeight} {entry.ImageWidth}x{entry.ImageHeight}" : "" });
        return query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(term => CultureInfo.InvariantCulture.CompareInfo.IndexOf(haystack, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
    }

    private AppState Prepare(AppState state)
    {
        Prune(state);
        return state;
    }

    private static void Normalize(AppState state)
    {
        state.Settings ??= new AppSettings();
        state.Settings.MaxHistory = Math.Clamp(state.Settings.MaxHistory, 100, 10000);
        state.Settings.RetentionDays = Math.Clamp(state.Settings.RetentionDays, 7, 365);
        if (state.Settings.Shortcut is not ("Win+V" or "Ctrl+Shift+V" or "Alt+Shift+V" or "Ctrl+V"))
            state.Settings.Shortcut = "Win+V";
        state.Entries ??= new();
        state.Entries = state.Entries.Where(entry => entry is not null).ToList();
        foreach (var entry in state.Entries) NormalizeEntry(entry);
        state.Folders = (state.Folders ?? new()).Where(folder => !string.IsNullOrWhiteSpace(folder))
            .Select(folder => folder.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var folder in state.Entries.Select(entry => entry.Folder).Where(folder => !string.IsNullOrWhiteSpace(folder)))
            if (!state.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) state.Folders.Add(folder);
    }

    private static void NormalizeEntry(ClipboardEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Id)) entry.Id = Guid.NewGuid().ToString("N");
        entry.Text ??= "";
        entry.Title ??= "";
        entry.Html ??= "";
        entry.Rtf ??= "";
        entry.ContentHash ??= "";
        entry.SourceApp ??= "";
        entry.Folder = entry.Folder?.Trim() ?? "";
        entry.Tags = (entry.Tags ?? new()).Where(tag => !string.IsNullOrWhiteSpace(tag)).Select(tag => tag.Trim().TrimStart('#')).Where(tag => tag.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!Enum.IsDefined(entry.Kind)) entry.Kind = ClipKind.Text;
    }

    private static long EstimateBytes(ClipboardEntry entry) =>
        (entry.ImageBytes?.LongLength ?? 0) + 2L * (entry.Text.Length + entry.Html.Length + entry.Rtf.Length + entry.Title.Length) + 1024;

    private static string FallbackHash(ClipboardEntry entry)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(((int)entry.Kind).ToString(CultureInfo.InvariantCulture) + "\0" + entry.Text + "\0" + entry.Html + "\0" + entry.Rtf));
        if (entry.ImageBytes is not null) hash.AppendData(entry.ImageBytes);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static bool TryRead(string path, out AppState? state)
    {
        state = null;
        byte[]? plaintext = null;
        try
        {
            var info = new FileInfo(path);
            if (info.Length < Header.Length + 1 || info.Length > MaxFileBytes) return false;
            var bytes = File.ReadAllBytes(path);
            if (!bytes.AsSpan(0, Header.Length).SequenceEqual(Header)) return false;
            plaintext = Dpapi.Unprotect(bytes.AsSpan(Header.Length).ToArray());
            state = JsonSerializer.Deserialize<AppState>(plaintext);
            return state is not null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or ArgumentException)
        {
            return false;
        }
        finally { if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext); }
    }
}
