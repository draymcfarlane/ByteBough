using ByteBough.Core.Cleanup;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Core.Suggestions;
using ByteBough.Windows.Cleanup;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ByteBough.App.Services;

/// <summary>The scan's drive on the Result page: "C: Windows", 64 GB free → 74.7 GB free.</summary>
public sealed record DriveBar(string Drive, string Label, long TotalBytes, long FreeBefore, long FreeAfter);

/// <summary>What a clean-up did, for the Result page. <paramref name="Batch"/> is its row in History.</summary>
public sealed record CleanupReport(string Batch, CleanupDestination Destination, string? Folder, string Drive, CleanupSummary Summary, DriveBar? Bar);

/// <summary>
/// Runs a clean-up the user confirmed twice: the pre-checks, then the Recycle Bin or move executor, then brings the
/// scan up to date (Explorer and the saved results) without a new scan. Call from the UI thread.
/// </summary>
public sealed partial class CleanupService(
    CleanupLock cleanupLock,
    CleanupLog log,
    IVolumeInfo volumes,
    AppState appState,
    ScanResultsStore results,
    SettingsService settings,
    SuggestionsService suggestions,
    ScanService scans) : ObservableObject
{
    /// <summary>True while files are being moved; Update now waits (call 31).</summary>
    [ObservableProperty]
    public partial bool IsRunning { get; private set; }

    /// <summary>Raised when the window's close button is pressed during a clean-up (the review dialog says to wait).</summary>
    public event EventHandler? CloseBlocked;

    /// <summary>
    /// Called when the window is about to close. True means a clean-up is running and the window must stay open:
    /// closing mid-move would leave copies behind and the log unfinished.
    /// </summary>
    public bool BlockClose()
    {
        if (!IsRunning)
        {
            return false;
        }

        CloseBlocked?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>The last clean-up's report, which the Result page shows.</summary>
    public CleanupReport? LastReport { get; private set; }

    /// <summary>Finds what's wrong with each item before Step 2 (too big for the Recycle Bin, gone, no room…).</summary>
    public Task<IReadOnlyList<Precheck>> CheckAsync(CleanupPlan plan)
    {
        ICleanupPrechecks prechecks = plan.Destination == CleanupDestination.RecycleBin
            ? new RecycleBinPrechecks(volumes)
            : new MovePrechecks(volumes);
        return Task.Run(() => prechecks.Check(plan));
    }

    /// <summary>
    /// Acts on the ticked items with no problem. Items still ticked with a problem are left alone and reported with
    /// their skip chip. Only call this after the second confirmation (safety rule 1).
    /// </summary>
    public async Task<CleanupReport> RunAsync(ScanSession session, IReadOnlyList<CleanupItem> ticked, IReadOnlyList<Precheck> prechecks,
        CleanupDestination destination, string? folder, IProgress<CleanupProgress> progress, CancellationToken ct)
    {
        IsRunning = true;
        try
        {
            // A duplicate search still reading files would find the ones about to go; it's offered again afterwards.
            if (appState.SuggestionsFor(session).DuplicateSearch == DuplicateSearchState.Running)
            {
                suggestions.StopDuplicateSearch(session);
            }

            var root = session.Root.FullPath;
            var drive = WinPath.IsDriveRoot(Path.GetPathRoot(root) ?? "") ? Path.GetPathRoot(root)!.TrimEnd('\\') : root;
            var freeBefore = await FreeBytesAsync(root);

            var acting = CleanupPlanner.ToAct(ticked, prechecks);
            ICleanupExecutor executor = destination == CleanupDestination.RecycleBin
                ? new RecycleBinExecutor(cleanupLock, log)
                : new MoveExecutor(volumes, cleanupLock, log);
            // Everything this clean-up logs, skipped items too, shares one batch: one row in History.
            var batch = CleanupPlan.NewBatch();
            // Step 2 can act on part of a row (a path with a problem stays); the Result page shows each row as ticked.
            var done = acting.Count > 0
                ? CleanupPlanner.ToTickedRows(await executor.RunAsync(new CleanupPlan(acting, destination, folder) { Batch = batch }, progress, ct), ticked)
                : [];
            var skipped = await Task.Run(() => LogSkips(batch, ticked, prechecks, destination, folder));

            // Something moved into a folder this scan covers is labeled again where it lands, by today's rules.
            var landsInScan = done.Any(o => CleanupSummary.IsDone(o.Kind) && o.NewPath is { } to && WinPath.IsSameOrUnder(to, root));
            var mineFolders = settings.Current.MineFolders;
            var labeler = landsInScan ? await Task.Run(() => scans.BuildLabeler(mineFolders)) : null;
            UpdateScan(session, done, labeler);
            var summary = CleanupSummary.From(ticked, [.. done, .. skipped]);
            var freeAfter = destination == CleanupDestination.RecycleBin
                ? freeBefore + summary.Freed // the Recycle Bin is on the same drive: this is what emptying it gives back
                : await FreeBytesAsync(root);
            var bar = await BarAsync(root, drive, freeBefore, freeAfter);

            LastReport = new CleanupReport(batch, destination, folder, drive, summary, bar);
            await ResaveAsync(session);
            return LastReport;
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <summary>Paths still ticked with a problem are left alone; each is still written to the log (safety rule 5).</summary>
    private IReadOnlyList<ItemOutcome> LogSkips(string batch, IReadOnlyList<CleanupItem> ticked, IReadOnlyList<Precheck> prechecks,
        CleanupDestination destination, string? folder)
    {
        var skipped = CleanupPlanner.Skipped(ticked, prechecks);
        foreach (var outcome in skipped)
        {
            try
            {
                log.Append(CleanupLogEntry.For(outcome, batch, destination, folder, DateTime.UtcNow));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Nothing was done to these, so there's nothing left unrecorded that changed a file.
            }
        }

        return skipped;
    }

    /// <summary>
    /// Takes what went out of the scan, so Explorer shows it without a rescan. Something moved into a folder the scan
    /// covers moves there in the tree, labeled again by <paramref name="labeler"/>. Duplicates that lost a copy are
    /// dropped, and the ticks are cleared.
    /// </summary>
    private void UpdateScan(ScanSession session, IReadOnlyList<ItemOutcome> outcomes, ILabeler? labeler)
    {
        var gone = new HashSet<ScanNode>(ReferenceEqualityComparer.Instance);
        foreach (var outcome in outcomes.Where(o => CleanupSummary.IsDone(o.Kind)))
        {
            if (outcome.Item.Nodes.FirstOrDefault(n => string.Equals(n.FullPath, outcome.Path, StringComparison.OrdinalIgnoreCase)) is not { } node)
            {
                continue;
            }

            gone.Add(node);
            var newFolder = outcome.NewPath is { } newPath && WinPath.GetParent(newPath) is { } parent
                ? TreeUpdate.Find(session.Root, parent)
                : null;
            if (newFolder is null || labeler is null || TreeUpdate.MoveInto(node, newFolder, WinPath.GetName(outcome.NewPath!), labeler) is null)
            {
                TreeUpdate.Remove(node);
            }
        }

        var state = appState.SuggestionsFor(session);
        state.TickedKeys.Clear();
        if (gone.Count > 0 && state.Duplicates is { } duplicates)
        {
            state.Duplicates = WithoutCleaned(duplicates, gone);
        }

        appState.NotifyLabelsChanged(session);
        _ = suggestions.RefreshAsync(session);
    }

    /// <summary>Drops cleaned copies from the duplicate groups; a group whose kept copy went, or that has nothing left to remove, goes.</summary>
    private static List<DuplicateGroup> WithoutCleaned(IReadOnlyList<DuplicateGroup> groups, HashSet<ScanNode> gone)
    {
        bool Cleaned(ScanNode node)
        {
            for (var n = node; n is not null; n = n.Parent)
            {
                if (gone.Contains(n))
                {
                    return true;
                }
            }

            return false;
        }

        return groups
            .Where(g => !Cleaned(g.Keep))
            .Select(g => g with { Remove = [.. g.Remove.Where(n => !Cleaned(n))] })
            .Where(g => g.Remove.Count > 0)
            .ToList();
    }

    /// <summary>Saves the updated tree over the scan's saved results, so reopening it shows the clean-up too.</summary>
    private async Task ResaveAsync(ScanSession session)
    {
        if (!session.Completion.IsCompletedSuccessfully)
        {
            return;
        }

        var header = new ScanResultHeader(ScanResultFile.CurrentVersion, session.Request.RootPath, DateTime.UtcNow,
            session.Request.ExpectedBytes, session.Completion.Result);
        var current = settings.Current;
        await Task.Run(() => results.Record(header, session.Root, current));
    }

    private Task<long> FreeBytesAsync(string path) => Task.Run(() =>
    {
        try
        {
            return volumes.FreeBytes(path);
        }
        catch (IOException)
        {
            return -1L;
        }
    });

    private static Task<DriveBar?> BarAsync(string root, string drive, long freeBefore, long freeAfter) => Task.Run<DriveBar?>(() =>
    {
        if (freeBefore < 0 || freeAfter < 0 || Path.GetPathRoot(root) is not { Length: > 0 } driveRoot || !WinPath.IsDriveRoot(driveRoot))
        {
            return null;
        }

        try
        {
            var info = new DriveInfo(driveRoot);
            var label = string.IsNullOrWhiteSpace(info.VolumeLabel) ? drive : $"{drive} {info.VolumeLabel}";
            return new DriveBar(drive, label, info.TotalSize, freeBefore, Math.Min(freeAfter, info.TotalSize));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    });
}
