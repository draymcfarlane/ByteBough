using ByteBough.Core.Cleanup;
using ByteBough.Core.Explorer;
using ByteBough.Core.Scanning;

namespace ByteBough.Windows.Cleanup;

/// <summary>
/// Moves a confirmed plan into a folder. One of the only two classes that touch user files. On the folder's own
/// drive an item is renamed into it. Across drives every item is copied and checked first, and the originals are
/// removed only when every copy worked (safety rule 4). Nothing in the folder is ever overwritten.
/// </summary>
public sealed class MoveExecutor(IVolumeInfo volumes, CleanupLock cleanupLock, CleanupLog log) : ICleanupExecutor
{
    private const int E_ACCESSDENIED = unchecked((int)0x80070005);
    private const int ERROR_SHARING_VIOLATION = unchecked((int)0x80070020);
    private const int ERROR_LOCK_VIOLATION = unchecked((int)0x80070021);

    /// <summary>A copy's name until it's checked: "photo.jpg.bytebough-partial". One cut short is plainly unfinished.</summary>
    internal const string PartialSuffix = ".bytebough-partial";

    // The attributes a copy keeps. The others (compressed, encrypted, sparse, links) describe how a file is stored.
    private const FileAttributes KeptAttributes =
        FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive | FileAttributes.NotContentIndexed;

    // Every file and folder, hidden and system ones too, one level at a time.
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    public Task<IReadOnlyList<ItemOutcome>> RunAsync(CleanupPlan plan, IProgress<CleanupProgress> progress, CancellationToken ct)
    {
        if (plan.Destination != CleanupDestination.Folder || plan.Folder is null)
        {
            throw new ArgumentException("This plan isn't a move to a folder.", nameof(plan));
        }

        return Task.Run<IReadOnlyList<ItemOutcome>>(() => Run(plan, plan.Folder, progress, ct), CancellationToken.None);
    }

    private List<ItemOutcome> Run(CleanupPlan plan, string folder, IProgress<CleanupProgress> progress, CancellationToken ct)
    {
        var work = plan.Items.SelectMany((item, row) => item.Nodes.Select(node => (Item: item, Row: row, Node: node))).ToList();
        var rows = plan.Items.Count;
        var batch = plan.Batch;

        // Safety rule 5: no clean-up without its log. If the log can't be written, nothing is touched.
        try
        {
            log.CheckWritable();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return work.Select(w => Outcome(w.Item, w.Node, OutcomeKind.Cancelled,
                detail: "The clean-up log couldn't be written, so nothing was touched.")).ToList();
        }

        var outcomes = new ItemOutcome?[work.Count];
        var logBroken = false;
        void Record(int index, ItemOutcome outcome)
        {
            outcomes[index] = outcome;
            if (logBroken)
            {
                return;
            }

            try
            {
                log.Append(CleanupLogEntry.For(outcome, batch, CleanupDestination.Folder, folder, DateTime.UtcNow));
            }
            catch (Exception)
            {
                logBroken = true;
            }
        }

        // Which paths are renamed (on the folder's own drive) and which are copied, decided once. Asking can fail
        // unexpectedly; then that path fails and the rest carry on.
        var folderVolume = VolumeIdOrNull(folder);
        var ways = work.Select(w => WayOf(w.Node.FullPath, folderVolume)).ToList();

        if (WhyNothingMoves(plan, folder, work.Select((w, i) => (w.Node, ways[i])).ToList()) is { } stop)
        {
            for (var i = 0; i < work.Count; i++)
            {
                Record(i, Outcome(work[i].Item, work[i].Node, stop.Kind, detail: stop.Detail));
            }

            progress.Report(new CleanupProgress(rows, rows, "") { Fraction = 1 });
            return [.. outcomes.Select(o => o!)];
        }

        // Step 1: rename what's on the folder's drive; copy and check everything else, until a copy fails.
        var copies = new List<(int Index, string Copy, List<Entry> Original)>();
        var copyFailed = false;
        for (var i = 0; i < work.Count; i++)
        {
            var (item, row, node) = work[i];

            // The words count rows, as Step 2 does ("Move 5 items", then "Moving 1 of 5"); the bar counts paths.
            progress.Report(new CleanupProgress(row, rows, item.Title) { Fraction = (double)i / work.Count });

            try
            {
                if (logBroken || ct.IsCancellationRequested)
                {
                    Record(i, Outcome(item, node, OutcomeKind.Cancelled,
                        detail: logBroken ? "The clean-up log couldn't be written, so ByteBough stopped." : null));
                }
                else if (ways[i].Error is { } error)
                {
                    Record(i, Outcome(item, node, OutcomeKind.Failed, detail: error));
                }
                else if (Recheck(item, node) is { } skip)
                {
                    Record(i, Outcome(item, node, skip.Kind, detail: skip.Detail));
                }
                else if (ways[i].IsRename)
                {
                    Record(i, Rename(item, node, folder));
                }
                else if (copyFailed)
                {
                    // Copying stops at the first failure: every original stays anyway, so more copies would only be left over.
                    Record(i, Outcome(item, node, OutcomeKind.Cancelled, detail: "Another item couldn't be copied, so this one wasn't moved."));
                }
                else
                {
                    var (copy, original, failure) = CopyAndCheck(node.FullPath, folder);
                    if (copy is not null && original is not null)
                    {
                        copies.Add((i, copy, original));
                    }
                    else
                    {
                        copyFailed = true;
                        Record(i, Outcome(item, node, OutcomeKind.Failed, detail: failure));
                    }
                }
            }
            catch (Exception e)
            {
                // Something unexpected fails only this path. Copies catch their own errors, so nothing is half copied here.
                Record(i, Outcome(item, node, OutcomeKind.Failed, detail: e.Message));
            }
        }

        // Step 2: the originals of the copies go only if every copy worked and nothing was cancelled. A cancel that
        // came while the last item was being copied is seen here, before anything is removed.
        progress.Report(new CleanupProgress(rows, rows, "") { Fraction = 1 });
        var keepReason = copyFailed ? "Another item couldn't be copied, so every original was kept."
            : ct.IsCancellationRequested || outcomes.Any(o => o?.Kind == OutcomeKind.Cancelled) ? "The move was cancelled, so every original was kept."
            : null;
        foreach (var (index, copy, original) in copies)
        {
            var (item, _, node) = work[index];
            var reason = logBroken ? "The clean-up log couldn't be written, so the original was kept." : keepReason;
            Record(index, reason is null
                ? RemoveOriginal(item, node, copy, original)
                : Outcome(item, node, OutcomeKind.CopiedOriginalKept, copy, reason));
        }

        return [.. outcomes.Select(o => o!)];
    }

    /// <summary>A path is renamed into the folder when it's on the folder's own drive, and copied otherwise.</summary>
    private readonly record struct Way(bool IsRename, string? Error);

    private Way WayOf(string path, string? folderVolume)
    {
        try
        {
            return new Way(MovePrechecks.IsRename(volumes, path, folderVolume), null);
        }
        catch (Exception e)
        {
            return new Way(false, e.Message);
        }
    }

    private string? VolumeIdOrNull(string folder)
    {
        try
        {
            return volumes.VolumeId(folder);
        }
        catch (Exception)
        {
            return null; // unknown: everything is copied and checked, the careful way
        }
    }

    /// <summary>What stops the whole move before anything is touched: the lock, the folder itself, or space.</summary>
    private (OutcomeKind Kind, string Detail)? WhyNothingMoves(CleanupPlan plan, string folder, List<(ScanNode Node, Way Way)> work)
    {
        if (!cleanupLock.Allows(folder))
        {
            return (OutcomeKind.Blocked, "The development build only moves things into its playground.");
        }

        if (CleanupPlanner.CheckFolder(plan) is { } problem)
        {
            return (OutcomeKind.Failed, problem);
        }

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (OutcomeKind.Failed, $"The folder couldn't be used: {e.Message}");
        }

        var needed = work
            .Where(w => w.Way is { IsRename: false, Error: null } && Exists(w.Node.FullPath))
            .Sum(w => MovePrechecks.CopySize(w.Node));
        return needed > 0 && FreeBytesOrMax(folder) < needed
            ? (OutcomeKind.Failed, CleanupWording.NotEnoughSpace(folder, needed))
            : null;
    }

    /// <summary>
    /// Checked again just before acting: it can still be ticked, the development lock allows it, it exists, and for a
    /// duplicate, the copy being kept is as it was.
    /// </summary>
    private (OutcomeKind Kind, string? Detail)? Recheck(CleanupItem item, ScanNode node)
    {
        if (!Selection.CanSelect(node))
        {
            return (OutcomeKind.Failed, "It can't be ticked any more, so it was left alone.");
        }

        if (!cleanupLock.Allows(node.FullPath))
        {
            return (OutcomeKind.Blocked, null);
        }

        if (!Exists(node.FullPath))
        {
            return (OutcomeKind.NotFound, null);
        }

        return item.Keep is { } keep && KeptCopy.Changed(keep) ? (OutcomeKind.SkippedKeptCopyChanged, null) : null;
    }

    private static ItemOutcome Rename(CleanupItem item, ScanNode node, string folder)
    {
        var path = node.FullPath;
        var isFolder = Directory.Exists(path);
        var target = FreeName(folder, Path.GetFileName(path), isFolder);
        try
        {
            if (isFolder)
            {
                Directory.Move(path, target);
            }
            else
            {
                File.Move(path, target, overwrite: false);
            }

            return Outcome(item, node, OutcomeKind.Moved, target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            var accessDenied = e is UnauthorizedAccessException or IOException { HResult: E_ACCESSDENIED };
            var kind = e switch
            {
                FileNotFoundException or DirectoryNotFoundException => OutcomeKind.NotFound,
                IOException { HResult: ERROR_SHARING_VIOLATION or ERROR_LOCK_VIOLATION } => OutcomeKind.InUse,

                // Windows says "access denied" when it won't rename a folder because a file inside is open.
                _ when accessDenied && isFolder && HasOpenFile(path) => OutcomeKind.InUse,
                _ when accessDenied => OutcomeKind.SkippedNeedsAdmin,
                _ => OutcomeKind.Failed,
            };
            return Outcome(item, node, kind, detail: e.Message);
        }
    }

    /// <summary>True when another program has a file in <paramref name="folder"/> open (it can't be opened exclusively).</summary>
    private static bool HasOpenFile(string folder)
    {
        var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true, RecurseSubdirectories = true };
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", options))
            {
                try
                {
                    using var handle = File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.None);
                }
                catch (IOException e) when (e.HResult is ERROR_SHARING_VIOLATION or ERROR_LOCK_VIOLATION)
                {
                    return true;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Can't read it: that's a permissions question, not an open file.
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The folder can't be listed, so nothing is known to be open in it.
        }

        return false;
    }

    /// <summary>
    /// Copies a file or folder into <paramref name="folder"/> under a temporary name ("photo.jpg.bytebough-partial"),
    /// checks the copy has the same files and folders, each file the same length, and only then gives it its real
    /// name. Returns where the copy is and what the original looked like, or why the copy failed. A failed copy is
    /// taken away again, but only the files and folders this copy made.
    /// </summary>
    private static (string? Copy, List<Entry>? Original, string? Failure) CopyAndCheck(string path, string folder)
    {
        var name = Path.GetFileName(path);
        var made = new List<string>();
        try
        {
            var isFolder = Directory.Exists(path);
            var partial = FreeName(folder, name + PartialSuffix, isFolder);
            var original = Snapshot(path);
            if (isFolder)
            {
                CopyFolder(new DirectoryInfo(path), partial, made);
            }
            else
            {
                CopyFile(new FileInfo(path), partial, made);
            }

            if (!Shape(Snapshot(partial)).SequenceEqual(Shape(original)))
            {
                Undo(made);
                return (null, null, $"The copy of {name} didn't match the original.");
            }

            var copy = FreeName(folder, name, isFolder);
            if (isFolder)
            {
                Directory.Move(partial, copy);
            }
            else
            {
                File.Move(partial, copy, overwrite: false);
            }

            return (copy, original, null);
        }
        catch (Exception e)
        {
            // Anything at all, not only a disk error: a copy that didn't finish never counts as one.
            Undo(made);
            return (null, null, $"Copying {name} failed: {e.Message}");
        }
    }

    private static void CopyFile(FileInfo source, string target, List<string> made)
    {
        source.CopyTo(target, overwrite: false);
        made.Add(target);
        File.SetCreationTimeUtc(target, source.CreationTimeUtc);
        File.SetLastWriteTimeUtc(target, source.LastWriteTimeUtc);
        File.SetLastAccessTimeUtc(target, source.LastAccessTimeUtc);
        File.SetAttributes(target, Settable(source.Attributes));
    }

    private static void CopyFolder(DirectoryInfo source, string target, List<string> made)
    {
        if (source.LinkTarget is not null)
        {
            throw new IOException($"{source.Name} is a link to another folder, so it can't be copied to another drive.");
        }

        if (Exists(target))
        {
            throw new IOException($"{target} already exists.");
        }

        Directory.CreateDirectory(target);
        made.Add(target);
        foreach (var info in source.EnumerateFileSystemInfos("*", Everything))
        {
            var inner = Path.Combine(target, info.Name);
            if (info is DirectoryInfo folder)
            {
                CopyFolder(folder, inner, made);
            }
            else
            {
                CopyFile((FileInfo)info, inner, made);
            }
        }

        // Dates last: copying files into the folder changes its last-write date.
        Directory.SetCreationTimeUtc(target, source.CreationTimeUtc);
        Directory.SetLastWriteTimeUtc(target, source.LastWriteTimeUtc);
        Directory.SetLastAccessTimeUtc(target, source.LastAccessTimeUtc);
        if ((source.Attributes & KeptAttributes) is var kept and not 0)
        {
            new DirectoryInfo(target).Attributes = kept | FileAttributes.Directory;
        }
    }

    /// <summary>Takes away what a failed copy made, newest first. A folder goes only if it's empty again.</summary>
    private static void Undo(List<string> made)
    {
        for (var i = made.Count - 1; i >= 0; i--)
        {
            try
            {
                if (Directory.Exists(made[i]))
                {
                    MakeWritable(new DirectoryInfo(made[i]));
                    Directory.Delete(made[i], recursive: false);
                }
                else
                {
                    File.SetAttributes(made[i], FileAttributes.Normal);
                    File.Delete(made[i]);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A leftover piece of a copy is harmless; the original is untouched.
            }
        }
    }

    /// <summary>
    /// Removes the original of a checked copy: a normal delete, as Windows does for a move (plan call 16), because
    /// the copy holds the data. If the original changed since it was copied, it stays.
    /// </summary>
    private static ItemOutcome RemoveOriginal(CleanupItem item, ScanNode node, string copy, List<Entry> original)
    {
        var path = node.FullPath;
        try
        {
            if (!Snapshot(path).SequenceEqual(original))
            {
                return Outcome(item, node, OutcomeKind.CopiedOriginalKept, copy, "It changed while it was being copied, so the original was kept.");
            }

            return RemoveCopied(path, original)
                ? Outcome(item, node, OutcomeKind.Moved, copy)
                : Outcome(item, node, OutcomeKind.CopiedOriginalKept, copy,
                    "Part of it changed or couldn't be removed while it was being moved, so that part stayed where it was.");
        }
        catch (Exception e)
        {
            return Outcome(item, node, OutcomeKind.CopiedOriginalKept, copy, $"The original couldn't be removed: {e.Message}");
        }
    }

    /// <summary>
    /// Removes exactly what was copied. Each file goes only if it still has the length and date it had when it was
    /// copied, checked right before it goes; then each folder, deepest first, only once it's empty. Anything added
    /// or changed since then has no copy, so it stays. True when the whole original is gone.
    /// </summary>
    internal static bool RemoveCopied(string path, List<Entry> copied)
    {
        if (!Directory.Exists(path))
        {
            return copied is [{ IsFolder: false } file] && RemoveIfUnchanged(path, file);
        }

        var all = true;
        foreach (var file in copied.Where(e => !e.IsFolder))
        {
            all &= RemoveIfUnchanged(Path.Join(path, file.RelativePath), file);
        }

        var folders = copied.Where(e => e.IsFolder)
            .Select(e => Path.Join(path, e.RelativePath))
            .OrderByDescending(p => p.Count(c => c == Path.DirectorySeparatorChar))
            .Append(path);
        foreach (var folder in folders)
        {
            all &= RemoveIfEmpty(folder);
        }

        return all;
    }

    private static bool RemoveIfUnchanged(string path, Entry copied)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return true; // already gone; its copy is safe
            }

            if (file.Length != copied.Length || file.LastWriteTimeUtc != copied.LastWriteUtc)
            {
                return false;
            }

            MakeWritable(file); // only now, so a file that stays keeps its ReadOnly
            file.Delete();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool RemoveIfEmpty(string path)
    {
        try
        {
            var folder = new DirectoryInfo(path);
            if (!folder.Exists)
            {
                return true;
            }

            if (folder.EnumerateFileSystemInfos("*", Everything).Any())
            {
                return false;
            }

            MakeWritable(folder);
            folder.Delete(recursive: false);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>"name.txt", then "name (2).txt", "name (3).txt"… the first that isn't taken. Folders: "name (2)".</summary>
    internal static string FreeName(string folder, string name, bool isFolder)
    {
        var stem = isFolder ? name : Path.GetFileNameWithoutExtension(name);
        var extension = isFolder ? "" : Path.GetExtension(name);
        var target = Path.Combine(folder, name);
        for (var n = 2; Exists(target); n++)
        {
            target = Path.Combine(folder, $"{stem} ({n}){extension}");
        }

        return target;
    }

    /// <summary>One file or folder inside an item: where it is, its length and its last-write date (files only).</summary>
    internal sealed record Entry(string RelativePath, bool IsFolder, long Length, DateTime LastWriteUtc);

    /// <summary>Every file and folder of an item, in name order. Refuses links to other folders.</summary>
    internal static List<Entry> Snapshot(string path)
    {
        if (File.Exists(path))
        {
            var file = new FileInfo(path);
            return [new Entry("", false, file.Length, file.LastWriteTimeUtc)];
        }

        var entries = new List<Entry>();
        Walk(new DirectoryInfo(path), "", entries);
        return entries;

        static void Walk(DirectoryInfo folder, string relative, List<Entry> entries)
        {
            if (folder.LinkTarget is not null)
            {
                throw new IOException($"{folder.Name} is a link to another folder, so it can't be copied to another drive.");
            }

            foreach (var info in folder.EnumerateFileSystemInfos("*", Everything).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
            {
                var inner = Path.Join(relative, info.Name);
                if (info is DirectoryInfo sub)
                {
                    entries.Add(new Entry(inner, true, 0, default));
                    Walk(sub, inner, entries);
                }
                else
                {
                    var file = (FileInfo)info;
                    entries.Add(new Entry(inner, false, file.Length, file.LastWriteTimeUtc));
                }
            }
        }
    }

    // A copy is checked by its shape: the same files and folders, each file the same length. Its dates aren't
    // compared, because drives like FAT32 and exFAT store them less precisely.
    private static IEnumerable<(string, bool, long)> Shape(List<Entry> entries) =>
        entries.Select(e => (e.RelativePath, e.IsFolder, e.Length));

    private static void MakeWritable(FileSystemInfo info)
    {
        if (info.Attributes.HasFlag(FileAttributes.ReadOnly))
        {
            var rest = info.Attributes & ~FileAttributes.ReadOnly;
            info.Attributes = rest == 0 ? FileAttributes.Normal : rest;
        }
    }

    private static FileAttributes Settable(FileAttributes attributes)
    {
        var kept = attributes & KeptAttributes;
        return kept == 0 ? FileAttributes.Normal : kept;
    }

    private long FreeBytesOrMax(string folder)
    {
        try
        {
            return volumes.FreeBytes(folder);
        }
        catch (IOException)
        {
            // Unknown: let it through. A copy that runs out of room fails, and then every original stays.
            return long.MaxValue;
        }
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static ItemOutcome Outcome(CleanupItem item, ScanNode node, OutcomeKind kind, string? newPath = null, string? detail = null) =>
        new(item, node.FullPath, kind, node.SizeOnDisk, newPath, detail);
}
