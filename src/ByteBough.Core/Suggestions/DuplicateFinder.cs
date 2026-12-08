using System.IO.Hashing;
using System.Text.RegularExpressions;
using ByteBough.Core.Labels;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>
/// Finds your files that have exactly the same contents. Only files of 1 MB or more that are on this PC
/// (not online-only) are looked at. Matching narrows down in three rounds, so most files are never read:
/// same size, then the same first and last 64 KB, then the same whole contents (xxHash128).
/// </summary>
public sealed partial class DuplicateFinder(IFileContents contents, KnownFolders folders)
{
    public const long MinimumSize = 1_048_576;

    private const int EdgeBytes = 65_536;
    private const long ReportEvery = 4 * 1_048_576;

    // Offline, FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: reading would download it.
    private const FileAttributes OnlineOnly = FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;

    /// <summary>Groups sorted by the space they'd free, largest first. Runs in the background.</summary>
    public Task<IReadOnlyList<DuplicateGroup>> FindAsync(ScanNode root, IProgress<DuplicateProgress>? progress, CancellationToken ct) =>
        Task.Run(() => Find(root, progress, ct), ct);

    private IReadOnlyList<DuplicateGroup> Find(ScanNode root, IProgress<DuplicateProgress>? progress, CancellationToken ct)
    {
        var buffer = new byte[1_048_576];
        var sameSize = Candidates(root)
            .GroupBy(file => file.LogicalSize)
            .Where(group => group.Count() > 1)
            .Select(group => group.ToList())
            .ToList();

        // To start with, assume every file will need its edges and then its whole contents read.
        var tracker = new Tracker(progress) { Total = sameSize.Sum(group => group.Sum(file => EdgeLength(file) + file.LogicalSize)) };

        // Round 2: the first and last 64 KB.
        var sameEdges = new List<List<ScanNode>>();
        foreach (var group in sameSize)
        {
            sameEdges.AddRange(GroupByHash(group, file => EdgeLength(file), stream => HashEdges(stream, buffer, tracker), tracker, ct));
        }

        tracker.Total = tracker.Done + sameEdges.Sum(group => group.Sum(file => file.LogicalSize));
        tracker.Report();

        // Round 3: the whole file.
        var duplicates = new List<DuplicateGroup>();
        foreach (var group in sameEdges)
        {
            var copies = GroupByHash(group, file => file.LogicalSize, stream => HashAll(stream, buffer, tracker, ct), tracker, ct);
            duplicates.AddRange(copies.Select(ChooseKeeper));
        }

        tracker.Total = tracker.Done;
        tracker.Report();

        return [.. duplicates
            .OrderByDescending(group => group.BytesSaved)
            .ThenBy(group => group.Keep.FullPath, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Your files of 1 MB or more on disk that are really on this PC.</summary>
    private static IEnumerable<ScanNode> Candidates(ScanNode root)
    {
        var stack = new Stack<ScanNode>();
        stack.Push(root);
        while (stack.TryPop(out var node))
        {
            if (node.Kind == NodeKind.File)
            {
                // A second hard link has SizeOnDisk 0 (the scan counts the file once), so it never gets here.
                if (node.Label.Kind == LabelKind.YourFiles && node.SizeOnDisk >= MinimumSize && (node.Attributes & OnlineOnly) == 0)
                {
                    yield return node;
                }

                continue;
            }

            foreach (var child in node.Children)
            {
                stack.Push(child);
            }
        }
    }

    /// <summary>Hashes each file and returns the groups of two or more with the same hash. Unreadable files drop out.</summary>
    private List<List<ScanNode>> GroupByHash(
        List<ScanNode> files,
        Func<ScanNode, long> expectedBytes,
        Func<Stream, UInt128> hash,
        Tracker tracker,
        CancellationToken ct)
    {
        var byHash = new Dictionary<UInt128, List<ScanNode>>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var before = tracker.Done;
            try
            {
                using var stream = contents.OpenRead(file.FullPath);
                var key = hash(stream);
                if (!byHash.TryGetValue(key, out var same))
                {
                    byHash[key] = same = [];
                }

                same.Add(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // In use, access denied or gone since the scan: it can't be compared, so it isn't offered.
                tracker.Total -= expectedBytes(file) - (tracker.Done - before);
            }

            tracker.Report();
        }

        return [.. byHash.Values.Where(same => same.Count > 1)];
    }

    private static UInt128 HashEdges(Stream stream, byte[] buffer, Tracker tracker)
    {
        var hasher = new XxHash128();
        var head = stream.ReadAtLeast(buffer.AsSpan(0, EdgeBytes), EdgeBytes, throwOnEndOfStream: false);
        hasher.Append(buffer.AsSpan(0, head));
        tracker.Add(head);

        var length = stream.Length;
        if (length > EdgeBytes)
        {
            stream.Seek(Math.Max(EdgeBytes, length - EdgeBytes), SeekOrigin.Begin);
            var tail = stream.ReadAtLeast(buffer.AsSpan(0, EdgeBytes), EdgeBytes, throwOnEndOfStream: false);
            hasher.Append(buffer.AsSpan(0, tail));
            tracker.Add(tail);
        }

        return hasher.GetCurrentHashAsUInt128();
    }

    private static UInt128 HashAll(Stream stream, byte[] buffer, Tracker tracker, CancellationToken ct)
    {
        var hasher = new XxHash128();
        int read;
        while ((read = stream.Read(buffer)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            hasher.Append(buffer.AsSpan(0, read));
            tracker.Add(read);
        }

        return hasher.GetCurrentHashAsUInt128();
    }

    /// <summary>
    /// Which copy stays, in this order of preference: one outside Downloads and Desktop; a name without a copy
    /// marker like "(1)" or "- Copy"; the oldest; the shortest path.
    /// </summary>
    private DuplicateGroup ChooseKeeper(List<ScanNode> copies)
    {
        var ordered = copies
            .Select(file => (File: file, Path: file.FullPath))
            .OrderBy(c => IsInDownloadsOrDesktop(c.Path) ? 1 : 0)
            .ThenBy(c => HasCopyMarker(c.File.Name) ? 1 : 0)
            .ThenBy(c => c.File.LastWriteUtc)
            .ThenBy(c => c.Path.Length)
            .ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .Select(c => c.File)
            .ToList();

        return new DuplicateGroup(ordered[0].SizeOnDisk, ordered[0], ordered[1..]);
    }

    private bool IsInDownloadsOrDesktop(string path) =>
        WinPath.IsSameOrUnder(path, folders.Downloads) || WinPath.IsSameOrUnder(path, folders.Desktop);

    private static bool HasCopyMarker(string name)
    {
        var dot = name.LastIndexOf('.');
        return CopyMarker().IsMatch(dot > 0 ? name[..dot] : name);
    }

    private static long EdgeLength(ScanNode file) => Math.Min(file.LogicalSize, 2L * EdgeBytes);

    // "Copy of report", "report - Copy", "report - Copy (2)", "report (1)".
    [GeneratedRegex(@"^Copy of |\s-\sCopy(\s\(\d+\))?$|\s\(\d+\)$", RegexOptions.IgnoreCase)]
    private static partial Regex CopyMarker();

    /// <summary>Counts bytes read and reports every 4 MB and after each file.</summary>
    private sealed class Tracker(IProgress<DuplicateProgress>? progress)
    {
        private long _lastReported = -1;

        public long Done { get; private set; }

        public long Total { get; set; }

        public void Add(long bytes)
        {
            Done += bytes;
            if (Done - _lastReported >= ReportEvery)
            {
                Report();
            }
        }

        public void Report()
        {
            _lastReported = Done;
            progress?.Report(new DuplicateProgress(Done, Math.Max(Total, Done)));
        }
    }
}
