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
    private const int ERROR_SHARING_VIOLATION = unchecked((int)0x80070020);
    private const int ERROR_LOCK_VIOLATION = unchecked((int)0x80070021);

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
        var work = plan.Items.SelectMany(item => item.Nodes.Select(node => (Item: item, Node: node))).ToList();
        var batch = Guid.NewGuid().ToString("N");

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
                log.Append(CleanupLogEntry.For(outcome, batch, CleanupDestination.Folder, DateTime.UtcNow));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logBroken = true;
            }
        }

        if (WhyNothingMoves(plan, folder, work) is { } stop)
        {
            for (var i = 0; i < work.Count; i++)
            {
                Record(i, Outcome(work[i].Item, work[i].Node, stop.Kind, detail: stop.Detail));
            }

            progress.Report(new CleanupProgress(work.Count, work.Count, ""));
            return [.. outcomes.Select(o => o!)];
        }

        // Step 1: rename what's on the folder's drive; copy and check everything else.
        var folderVolume = volumes.VolumeId(folder);
        var copies = new List<(int Index, string Copy, List<Entry> Original)>();
        var copyFailed = false;
        for (var i = 0; i < work.Count; i++)
        {
            var (item, node) = work[i];
            progress.Report(new CleanupProgress(i, work.Count, item.Title));

            if (logBroken || ct.IsCancellationRequested)
            {
                Record(i, Outcome(item, node, OutcomeKind.Cancelled,
                    detail: logBroken ? "The clean-up log couldn't be written, so ByteBough stopped." : null));
            }
            else if (Recheck(node) is { } skip)
            {
                Record(i, Outcome(item, node, skip.Kind, detail: skip.Detail));
            }
            else if (MovePrechecks.IsRename(volumes, node.FullPath, folderVolume))
            {
                Record(i, Rename(item, node, folder));
            }
            else
            {
                var copy = FreeName(folder, Path.GetFileName(node.FullPath), Directory.Exists(node.FullPath));
                var (original, failure) = CopyAndCheck(node.FullPath, copy);
                if (original is not null)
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

        // Step 2: the originals of the copies go only if every copy worked and nothing was cancelled.
        var keepReason = copyFailed ? "Another item couldn't be copied, so every original was kept."
            : outcomes.Any(o => o?.Kind == OutcomeKind.Cancelled) ? "The move was cancelled, so every original was kept."
            : null;
        foreach (var (index, copy, original) in copies)
        {
            var (item, node) = work[index];
            var reason = logBroken ? "The clean-up log couldn't be written, so the original was kept." : keepReason;
            Record(index, reason is null
                ? RemoveOriginal(item, node, copy, original)
                : Outcome(item, node, OutcomeKind.CopiedOriginalKept, copy, reason));
        }

        progress.Report(new CleanupProgress(work.Count, work.Count, ""));
        return [.. outcomes.Select(o => o!)];
    }

    /// <summary>What stops the whole move before anything is touched: the lock, the folder itself, or space.</summary>
    private (OutcomeKind Kind, string Detail)? WhyNothingMoves(CleanupPlan plan, string folder, List<(CleanupItem Item, ScanNode Node)> work)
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

        var folderVolume = volumes.VolumeId(folder);
        var needed = work
            .Where(w => Exists(w.Node.FullPath) && !MovePrechecks.IsRename(volumes, w.Node.FullPath, folderVolume))
            .Sum(w => MovePrechecks.CopySize(w.Node));
        return needed > 0 && FreeBytesOrMax(folder) < needed
            ? (OutcomeKind.Failed, CleanupWording.NotEnoughSpace(folder, needed))
            : null;
    }

    /// <summary>Checked again just before acting: it can still be ticked, the development lock allows it, it exists.</summary>
    private (OutcomeKind Kind, string? Detail)? Recheck(ScanNode node)
    {
        if (!Selection.CanSelect(node))
        {
            return (OutcomeKind.Failed, "It can't be ticked any more, so it was left alone.");
        }

        if (!cleanupLock.Allows(node.FullPath))
        {
            return (OutcomeKind.Blocked, null);
        }

        return Exists(node.FullPath) ? null : (OutcomeKind.NotFound, null);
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
            var kind = e switch
            {
                FileNotFoundException or DirectoryNotFoundException => OutcomeKind.NotFound,
                UnauthorizedAccessException => OutcomeKind.SkippedNeedsAdmin,
                IOException { HResult: ERROR_SHARING_VIOLATION or ERROR_LOCK_VIOLATION } => OutcomeKind.InUse,
                _ => OutcomeKind.Failed,
            };
            return Outcome(item, node, kind, detail: e.Message);
        }
    }

    /// <summary>
    /// Copies a file or folder and checks the copy has the same files and folders, each file the same length.
    /// Returns what the original looked like, or why the copy failed. A failed copy is taken away again, but only
    /// the files and folders this copy made.
    /// </summary>
    private static (List<Entry>? Original, string? Failure) CopyAndCheck(string path, string copy)
    {
        var made = new List<string>();
        try
        {
            var original = Snapshot(path);
            if (File.Exists(path))
            {
                CopyFile(new FileInfo(path), copy, made);
            }
            else
            {
                CopyFolder(new DirectoryInfo(path), copy, made);
            }

            if (!Shape(Snapshot(copy)).SequenceEqual(Shape(original)))
            {
                Undo(made);
                return (null, $"The copy of {Path.GetFileName(path)} didn't match the original.");
            }

            return (original, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Undo(made);
            return (null, $"Copying {Path.GetFileName(path)} failed: {e.Message}");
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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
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
