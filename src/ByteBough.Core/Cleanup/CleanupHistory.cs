using ByteBough.Core.Formatting;
using ByteBough.Core.Paths;

namespace ByteBough.Core.Cleanup;

/// <summary>One path of a clean-up on the History page: where it was, how big, and what happened to it.</summary>
/// <param name="Went">True when it's in the Recycle Bin or was moved.</param>
/// <param name="ResultText">The Result page's chip for it, such as "In Recycle Bin" or "In use".</param>
public sealed record HistoryItem(string Path, long Size, bool Went, string ResultText);

/// <summary>One clean-up (one batch in the log): a row on the History page.</summary>
/// <param name="WhenUtc">When its first item was logged.</param>
/// <param name="WentTo">"Recycle Bin", the folder, or "E:\Archive (nothing moved)".</param>
/// <param name="Folder">The folder a move went to; null for the Recycle Bin.</param>
/// <param name="Size">What went (call 15).</param>
/// <param name="Freed">What went to the Recycle Bin or to another drive. A move within a drive frees nothing.</param>
public sealed record HistoryBatch(string Id, DateTime WhenUtc, string Title, string WentTo, bool ToRecycleBin,
    string? Folder, long Size, long Freed, IReadOnlyList<HistoryItem> Items);

/// <summary>The History page's rows, newest first, read from the clean-up log.</summary>
public sealed record CleanupHistory(IReadOnlyList<HistoryBatch> Batches, long FreedTotal)
{
    public static CleanupHistory From(IReadOnlyList<CleanupLogEntry> entries)
    {
        var byBatch = new Dictionary<string, List<CleanupLogEntry>>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (!byBatch.TryGetValue(entry.Batch, out var list))
            {
                byBatch[entry.Batch] = list = [];
            }

            list.Add(entry);
        }

        var batches = byBatch.Select(pair => BatchOf(pair.Key, pair.Value)).OrderByDescending(b => b.WhenUtc).ToList();
        return new CleanupHistory(batches, batches.Sum(b => b.Freed));
    }

    /// <summary>True when the entry's path is in the Recycle Bin or was moved.</summary>
    internal static bool Went(CleanupLogEntry entry) =>
        entry.Result is nameof(OutcomeKind.Recycled) or nameof(OutcomeKind.Moved);

    /// <summary>The Result page's chip for the entry ("Skipped: in use"), or the raw result if it's one ByteBough doesn't know.</summary>
    internal static string ResultText(CleanupLogEntry entry) =>
        Enum.TryParse<OutcomeKind>(entry.Result, out var kind) && Enum.GetName(kind) == entry.Result
            ? CleanupWording.Chip(kind)
            : entry.Result;

    /// <summary>The History title (call 14): one item's title, "214 old downloads", or "5 items from C: (caches, old versions)".</summary>
    internal static string TitleOf(IReadOnlyList<CleanupLogEntry> entries)
    {
        var went = entries.Where(Went).ToList();
        var basis = went.Count > 0 ? went : entries;

        // Items are counted by title. Lines from before titles were logged count one item per path.
        var items = new Dictionary<string, (long Size, string? Kind)>(StringComparer.Ordinal);
        foreach (var entry in basis)
        {
            var key = entry.Title ?? entry.Path;
            items[key] = items.TryGetValue(key, out var item) ? (item.Size + entry.Size, item.Kind ?? entry.Kind) : (entry.Size, entry.Kind);
        }

        if (items.Count == 1)
        {
            return basis[0].Title ?? WinPath.GetName(basis[0].Path);
        }

        var count = CountFormat.Full(items.Count);
        var words = items.Values.Select(i => (Word: KindWord(i.Kind), i.Size)).ToList();
        if (words[0].Word is { OneKindTitle: true } only && words.All(w => w.Word == only))
        {
            return $"{count} {only.Text}";
        }

        var kinds = words
            .Where(w => w.Word is not null)
            .GroupBy(w => w.Word!.Text)
            .OrderByDescending(g => g.Sum(w => w.Size))
            .Take(3)
            .Select(g => g.Key)
            .ToList();
        var title = $"{count} items from {DriveOf(basis[0].Path)}";
        return kinds.Count > 0 ? $"{title} ({string.Join(", ", kinds)})" : title;
    }

    private static HistoryBatch BatchOf(string id, List<CleanupLogEntry> entries)
    {
        var toRecycleBin = entries[0].Action != "move";
        var went = entries.Where(Went).ToList();
        var size = went.Sum(e => e.Size);
        var freed = toRecycleBin ? size : went.Where(e => e.To is not null && !SameDrive(e.Path, e.To)).Sum(e => e.Size);

        // Lines from before the folder was logged: the folder a move put its first item in.
        var folder = toRecycleBin
            ? null
            : entries.Select(e => e.Folder).FirstOrDefault(f => !string.IsNullOrEmpty(f))
                ?? entries.Where(e => e.To is not null).Select(e => WinPath.GetParent(e.To!)).FirstOrDefault();
        var where = toRecycleBin ? "Recycle Bin" : folder;
        var wentTo = where is null ? "Nothing moved" : went.Count > 0 ? where : $"{where} (nothing moved)";

        return new HistoryBatch(id, entries.Min(e => AsUtc(e.Utc)), TitleOf(entries), wentTo, toRecycleBin, folder, size, freed,
            entries.Select(e => new HistoryItem(e.Path, e.Size, Went(e), ResultText(e))).ToList());
    }

    internal static DateTime AsUtc(DateTime time) => time.Kind switch
    {
        DateTimeKind.Local => time.ToUniversalTime(),
        _ => DateTime.SpecifyKind(time, DateTimeKind.Utc),
    };

    /// <summary>"C:" for C:\Users\you, or "\\server\share" for a network path.</summary>
    private static string DriveOf(string path)
    {
        if (path.Length >= 2 && path[1] == ':')
        {
            return char.ToUpperInvariant(path[0]) + ":";
        }

        var parts = path.Split(WinPath.Separator, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && path.StartsWith(@"\\", StringComparison.Ordinal) ? $@"\\{parts[0]}\{parts[1]}" : path;
    }

    private static bool SameDrive(string a, string b) => string.Equals(DriveOf(a), DriveOf(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>The words a History title uses for a label kind; null for lines from before kinds were logged.</summary>
    private static KindWords? KindWord(string? kind) => kind switch
    {
        null => null,
        "Cache" => KindWords.Caches,
        "Temp" => KindWords.TempFiles,
        "LikelyVersion" => KindWords.OldVersions,
        "OldDownload" => KindWords.OldDownloads,
        "Duplicate" => KindWords.Duplicates,
        "AppOwned" or "AppData" or "InstalledApps" => KindWords.AppFiles,
        "YourFiles" => KindWords.YourFiles,
        _ => KindWords.OtherFiles,
    };

    /// <summary>A kind's word, and whether "{n} {word}" may title a row of only that kind ("your files" only appear in a mix).</summary>
    private sealed record KindWords(string Text, bool OneKindTitle)
    {
        public static readonly KindWords Caches = new("caches", true);
        public static readonly KindWords TempFiles = new("temp files", true);
        public static readonly KindWords OldVersions = new("old versions", true);
        public static readonly KindWords OldDownloads = new("old downloads", true);
        public static readonly KindWords Duplicates = new("duplicates", true);
        public static readonly KindWords AppFiles = new("app files", true);
        public static readonly KindWords YourFiles = new("your files", false);
        public static readonly KindWords OtherFiles = new("other files", false);
    }
}
