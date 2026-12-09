using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using ByteBough.Core.Settings;

namespace ByteBough.Core.Scans;

/// <summary>
/// Home's "Recent scans" and the saved results behind them. The list (recent-scans.json) always lives in
/// ByteBough's own folder; result files go to the folder the user picked in Settings.
/// </summary>
/// <remarks>
/// ByteBough only ever removes its own result files: one is removed only when it drops off the list, ends in
/// ".bbscan" and starts with ByteBough's header. Read and write problems never surface as errors: a result
/// that can't be saved just means that scan shows "Scan again".
/// </remarks>
public sealed class ScanResultsStore(string appDataFolder)
{
    public const string ResultExtension = ".bbscan";

    private readonly Lock _lock = new();
    private readonly string _indexFile = Path.Combine(appDataFolder, "recent-scans.json");
    private RecentScansList? _list;

    /// <summary>Where result files go unless the user picks another folder.</summary>
    public string DefaultResultsFolder { get; } = Path.Combine(appDataFolder, "scans");

    /// <summary>Newest first.</summary>
    public IReadOnlyList<RecentScan> Recent
    {
        get
        {
            lock (_lock)
            {
                return [.. List.Items];
            }
        }
    }

    private RecentScansList List => _list ??= LoadIndex();

    /// <summary>
    /// Adds a finished (or cancelled) scan to the list, saving its whole tree first when
    /// <see cref="AppSettings.SaveFullResults"/> is on. Can take a moment for a big drive: call it off the UI thread.
    /// </summary>
    public RecentScan Record(ScanResultHeader header, ScanNode root, AppSettings settings)
    {
        var resultFile = settings.SaveFullResults ? TryWriteResult(header, root, settings.ResultsFolder ?? DefaultResultsFolder) : null;
        var scan = new RecentScan(header.RootPath, header.ScannedUtc, root.SizeOnDisk, root.FileCount, resultFile,
            Partial: header.Outcome == ScanOutcome.Cancelled);

        lock (_lock)
        {
            var dropped = List.Add(scan);
            SaveIndex();

            // A rescan in the same second reuses the file name, so never remove a file the list still points at.
            var stillListed = List.Items.Select(s => s.ResultFile).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var old in dropped)
            {
                if (old.ResultFile is { } file && !stillListed.Contains(file))
                {
                    RemoveIfOurs(file);
                }
            }
        }

        return scan;
    }

    /// <summary>The saved tree for <paramref name="scan"/>, unlabeled; null if there's no file or it can't be read.</summary>
    public (ScanResultHeader Header, ScanNode Root)? Open(RecentScan scan)
    {
        if (scan.ResultFile is not { } file)
        {
            return null;
        }

        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1 << 16);
            return ScanResultFile.Read(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Space used by the result files of the scans on the list.</summary>
    public long SavedBytes()
    {
        long total = 0;
        foreach (var file in Recent.Select(s => s.ResultFile).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var info = new FileInfo(file);
                total += info.Exists ? info.Length : 0;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // Not counted.
            }
        }

        return total;
    }

    /// <summary>"20261201-093000-Downloads.bbscan": local time of the scan, then the drive letter or folder name.</summary>
    internal static string FileNameFor(ScanResultHeader header)
    {
        var name = new string(WinPath.GetName(header.RootPath)
            .Select(c => c < ' ' || "<>:\"/\\|?*".Contains(c) ? '_' : c)
            .ToArray())
            .Trim('_', ' ', '.');
        if (name.Length == 0)
        {
            name = "scan";
        }
        else if (name.Length > 60)
        {
            name = name[..60].TrimEnd(' ', '.');
        }

        return $"{header.ScannedUtc.ToLocalTime():yyyyMMdd-HHmmss}-{name}{ResultExtension}";
    }

    private static string? TryWriteResult(ScanResultHeader header, ScanNode root, string folder)
    {
        string? temp = null;
        try
        {
            Directory.CreateDirectory(folder);
            var file = FreeName(Path.GetFullPath(Path.Combine(folder, FileNameFor(header))));

            // Write a temporary file, then swap it in, so a crash mid-write never leaves half a result behind.
            temp = file + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 1 << 16))
            {
                ScanResultFile.Write(stream, header, root);
            }

            File.Move(temp, file, overwrite: true);
            return file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (temp is not null)
            {
                TryDelete(temp);
            }

            return null;
        }
    }

    /// <summary>The name itself if it's free or holds an older ByteBough result; otherwise "name-2.bbscan", "name-3.bbscan"…</summary>
    private static string FreeName(string file)
    {
        var candidate = file;
        for (var n = 2; File.Exists(candidate) && !IsOurs(candidate); n++)
        {
            candidate = file[..^ResultExtension.Length] + $"-{n}" + ResultExtension;
        }

        return candidate;
    }

    private static bool IsOurs(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return ScanResultFile.HasOurHeader(stream);
    }

    private static void RemoveIfOurs(string file)
    {
        try
        {
            if (file.EndsWith(ResultExtension, StringComparison.OrdinalIgnoreCase) && File.Exists(file) && IsOurs(file))
            {
                File.Delete(file);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // It stays; it's only a stale result file.
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A stray .tmp file of our own; harmless.
        }
    }

    private RecentScansList LoadIndex()
    {
        try
        {
            return RecentScansList.Load(File.Exists(_indexFile) ? File.ReadAllText(_indexFile) : "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return RecentScansList.Load("");
        }
    }

    private void SaveIndex()
    {
        try
        {
            Directory.CreateDirectory(appDataFolder);
            var temp = _indexFile + ".tmp";
            File.WriteAllText(temp, List.ToJson());
            File.Move(temp, _indexFile, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The list just won't survive a restart.
        }
    }
}
