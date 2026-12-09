using System.Security.AccessControl;
using System.Security.Principal;
using ByteBough.Core.Cleanup;
using ByteBough.Windows.Cleanup;
using static ByteBough.Windows.Tests.Cleanup.TestTree;

namespace ByteBough.Windows.Tests.Cleanup;

// These send small bytebough-test-… files to the real Recycle Bin (plan call 24), always from %TEMP%\ByteBough.Tests.
public class RecycleBinExecutorTests
{
    // Allows %TEMP%\ByteBough.Tests, where every TempFolder lives, and no playground.
    private static readonly CleanupLock TestsOnly = CleanupLock.Development(@"C:\nowhere", Path.GetTempPath());

    private static Task<IReadOnlyList<ItemOutcome>> RunAsync(CleanupPlan plan, CleanupLog log, CleanupLock? cleanupLock = null,
        IProgress<CleanupProgress>? progress = null, CancellationTokenSource? cancel = null) =>
        new RecycleBinExecutor(cleanupLock ?? TestsOnly, log)
            .RunAsync(plan, progress ?? new Progress<CleanupProgress>(), cancel?.Token ?? TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Recycles_a_file_and_a_folder()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}.txt", 10);
        temp.File($@"{name}-folder\inside.txt", 20);
        var root = await ScanAsync(temp.Root);

        var outcomes = await RunAsync(Plan(root, $"{name}.txt", $"{name}-folder"), new CleanupLog(logs.Root));

        Assert.Equal([OutcomeKind.Recycled, OutcomeKind.Recycled], outcomes.Select(o => o.Kind));
        Assert.Equal([temp.PathOf($"{name}.txt"), temp.PathOf($"{name}-folder")], outcomes.Select(o => o.Path));
        Assert.False(File.Exists(temp.PathOf($"{name}.txt")));
        Assert.False(Directory.Exists(temp.PathOf($"{name}-folder")));
    }

    [Fact]
    public async Task Recycling_a_junction_leaves_the_folder_it_points_to()
    {
        // Explorer lists a junction at 0 B and it can be ticked: only the link may go, never what it points to.
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($@"{name}-real\inside.txt", 20);
        temp.Junction($"{name}-link", $"{name}-real");
        var root = await ScanAsync(temp.Root);

        var outcomes = await RunAsync(Plan(root, $"{name}-link"), new CleanupLog(logs.Root));

        Assert.Equal([OutcomeKind.Recycled], outcomes.Select(o => o.Kind));
        Assert.False(Directory.Exists(temp.PathOf($"{name}-link")));
        Assert.True(File.Exists(temp.PathOf($@"{name}-real\inside.txt")));
    }

    [Fact]
    public async Task Missing_item_is_not_found_and_the_rest_continue()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var gone = temp.File($"{name}-gone.txt", 10);
        temp.File($"{name}.txt", 10);
        var root = await ScanAsync(temp.Root);
        File.Delete(gone);

        var outcomes = await RunAsync(Plan(root, $"{name}-gone.txt", $"{name}.txt"), new CleanupLog(logs.Root));

        Assert.Equal([OutcomeKind.NotFound, OutcomeKind.Recycled], outcomes.Select(o => o.Kind));
        Assert.False(File.Exists(temp.PathOf($"{name}.txt")));
    }

    [Fact]
    public async Task Locked_file_is_in_use_and_the_rest_continue()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var locked = temp.File($"{name}-locked.txt", 10);
        temp.File($"{name}.txt", 10);
        var root = await ScanAsync(temp.Root);

        IReadOnlyList<ItemOutcome> outcomes;
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            outcomes = await RunAsync(Plan(root, $"{name}-locked.txt", $"{name}.txt"), new CleanupLog(logs.Root));
        }

        Assert.Equal([OutcomeKind.InUse, OutcomeKind.Recycled], outcomes.Select(o => o.Kind));
        Assert.True(File.Exists(locked));
        Assert.False(File.Exists(temp.PathOf($"{name}.txt")));
    }

    [Fact]
    public async Task Access_denied_needs_admin_and_the_rest_continue()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var guarded = temp.File($@"{name}-guarded\{name}.txt", 10);
        temp.File($"{name}.txt", 10);
        var root = await ScanAsync(temp.Root);

        IReadOnlyList<ItemOutcome> outcomes;
        using (DenyDelete(guarded))
        {
            outcomes = await RunAsync(Plan(root, $@"{name}-guarded\{name}.txt", $"{name}.txt"), new CleanupLog(logs.Root));
        }

        Assert.Equal([OutcomeKind.SkippedNeedsAdmin, OutcomeKind.Recycled], outcomes.Select(o => o.Kind));
        Assert.True(File.Exists(guarded));
        Assert.False(File.Exists(temp.PathOf($"{name}.txt")));
    }

    [Fact]
    public async Task Path_outside_the_lock_is_blocked_and_untouched()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}.txt", 10);
        temp.File($@"{name}-folder\inside.txt", 10);
        var root = await ScanAsync(temp.Root);
        var elsewhere = CleanupLock.Development(@"C:\nowhere", @"C:\nowhere");

        var outcomes = await RunAsync(Plan(root, $"{name}.txt", $"{name}-folder"), new CleanupLog(logs.Root), elsewhere);

        Assert.Equal([OutcomeKind.Blocked, OutcomeKind.Blocked], outcomes.Select(o => o.Kind));
        Assert.True(File.Exists(temp.PathOf($"{name}.txt")));
        Assert.True(File.Exists(temp.PathOf($@"{name}-folder\inside.txt")));
    }

    [Fact]
    public async Task Item_that_can_no_longer_be_ticked_is_left_alone()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}.txt", 10);
        var root = await ScanAsync(temp.Root, node => node.Name.StartsWith("bytebough-test-", StringComparison.Ordinal) ? SystemItem : Yours);

        var outcome = Assert.Single(await RunAsync(Plan(root, $"{name}.txt"), new CleanupLog(logs.Root)));

        Assert.Equal(OutcomeKind.Failed, outcome.Kind);
        Assert.True(File.Exists(temp.PathOf($"{name}.txt")));
    }

    [Fact]
    public async Task Every_outcome_is_logged()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var gone = temp.File($"{name}-gone.txt", 10);
        temp.File($"{name}.txt", 10);
        var root = await ScanAsync(temp.Root);
        File.Delete(gone);
        var log = new CleanupLog(logs.Root);

        var plan = Plan(root, $"{name}-gone.txt", $"{name}.txt");

        var outcomes = await RunAsync(plan, log);

        var entries = log.ReadAll();
        Assert.Equal(outcomes.Select(o => (o.Path, o.Kind.ToString())), entries.Select(e => (e.Path, e.Result)));
        Assert.All(entries, e => Assert.Equal("recycle", e.Action));
        Assert.All(entries, e => Assert.Equal(plan.Batch, e.Batch));
        Assert.Equal([$"{name}-gone.txt", $"{name}.txt"], entries.Select(e => e.Title));
        Assert.All(entries, e => Assert.Null(e.Folder));
    }

    [Fact]
    public async Task Cancel_stops_before_the_next_item()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}-1.txt", 10);
        temp.File($"{name}-2.txt", 10);
        var root = await ScanAsync(temp.Root);
        using var cancel = new CancellationTokenSource();
        var log = new CleanupLog(logs.Root);

        var outcomes = await RunAsync(Plan(root, $"{name}-1.txt", $"{name}-2.txt"), log,
            progress: new CancelAfterFirst(cancel), cancel: cancel);

        Assert.Equal([OutcomeKind.Recycled, OutcomeKind.Cancelled], outcomes.Select(o => o.Kind));
        Assert.True(File.Exists(temp.PathOf($"{name}-2.txt")));
        Assert.Equal(2, log.ReadAll().Count);
    }

    [Fact]
    public async Task Nothing_happens_when_the_log_cant_be_written()
    {
        using var temp = new TempFolder();
        var name = TestName();
        temp.File($"{name}.txt", 10);
        var notAFolder = temp.File("not-a-folder", 0);
        var root = await ScanAsync(temp.Root);

        var outcome = Assert.Single(await RunAsync(Plan(root, $"{name}.txt"), new CleanupLog(notAFolder)));

        Assert.Equal(OutcomeKind.Cancelled, outcome.Kind);
        Assert.True(File.Exists(temp.PathOf($"{name}.txt")));
    }

    // The guard: Windows can't recycle on a subst drive, so "recycle" there would delete permanently. The
    // pre-checks can't read a subst drive's limits, so the guard is all that stands in the way, for files and
    // for folders (caches and temp folders are the usual picks), and nothing inside a folder may go first.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Drive_without_a_Recycle_Bin_skips_instead_of_deleting(bool folder)
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var item = folder ? $"{name}-folder" : $"{name}.txt";
        var file = temp.File(folder ? $@"ByteBough-Playground\{item}\inside.txt" : $@"ByteBough-Playground\{item}", 10);
        using var drive = SubstDrive.Map(temp.Root);
        var root = await ScanAsync(drive.Root + "ByteBough-Playground");
        var playgroundOnDrive = CleanupLock.Development(drive.Root, @"C:\nowhere");

        var outcome = Assert.Single(await RunAsync(Plan(root, item), new CleanupLog(logs.Root), playgroundOnDrive));

        Assert.Equal(OutcomeKind.SkippedNoRecycleBin, outcome.Kind);
        Assert.True(File.Exists(file));
        Assert.Equal(10, new FileInfo(file).Length);
    }

    [Fact]
    public void Sink_refuses_a_delete_Windows_would_not_recycle()
    {
        var permanent = new FileOperationSink();
        var recycle = new FileOperationSink();

        Assert.NotEqual(0, permanent.PreDeleteItem(0, 0));
        Assert.Equal(0, recycle.PreDeleteItem(FileOperationSink.TSF_DELETE_RECYCLE_IF_POSSIBLE, 0));

        Assert.True(permanent.RefusedPermanentDelete);
        Assert.False(recycle.RefusedPermanentDelete);
    }

    /// <summary>Denies the current user deleting this file (and its folder deleting children) until Dispose.</summary>
    private static IDisposable DenyDelete(string file)
    {
        var me = WindowsIdentity.GetCurrent().User!;
        var fileInfo = new FileInfo(file);
        var folderInfo = fileInfo.Directory!;
        var fileRule = new FileSystemAccessRule(me, FileSystemRights.Delete, AccessControlType.Deny);
        var folderRule = new FileSystemAccessRule(me, FileSystemRights.DeleteSubdirectoriesAndFiles, AccessControlType.Deny);

        var fileAcl = fileInfo.GetAccessControl();
        fileAcl.AddAccessRule(fileRule);
        fileInfo.SetAccessControl(fileAcl);
        var folderAcl = folderInfo.GetAccessControl();
        folderAcl.AddAccessRule(folderRule);
        folderInfo.SetAccessControl(folderAcl);

        return new Undo(() =>
        {
            var folderAcl = folderInfo.GetAccessControl();
            folderAcl.RemoveAccessRule(folderRule);
            folderInfo.SetAccessControl(folderAcl);
            var fileAcl = fileInfo.GetAccessControl();
            fileAcl.RemoveAccessRule(fileRule);
            fileInfo.SetAccessControl(fileAcl);
        });
    }

    // ---- Task 10 ----

    [Fact]
    public async Task Progress_counts_items()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}-a1.txt", 10);
        temp.File($"{name}-a2.txt", 10);
        temp.File($"{name}-b.txt", 10);
        var root = await ScanAsync(temp.Root);
        var a = new CleanupItem("row a", [Find(root, $"{name}-a1.txt"), Find(root, $"{name}-a2.txt")], 20);
        var b = new CleanupItem("row b", [Find(root, $"{name}-b.txt")], 10);
        var progress = new ProgressLog();

        await RunAsync(new CleanupPlan([a, b], CleanupDestination.RecycleBin, null), new CleanupLog(logs.Root), progress: progress);

        // "Move 2 items" is followed by "Moving 1 of 2", "Moving 2 of 2": rows, not paths. The bar moves by paths,
        // so a row of hundreds of files doesn't leave it standing still.
        Assert.All(progress.Reports, r => Assert.Equal(2, r.Total));
        Assert.Equal([(0, "row a", 0.0), (0, "row a", 1.0 / 3), (1, "row b", 2.0 / 3), (2, "", 1.0)],
            progress.Reports.Select(r => (r.Done, r.CurrentTitle, r.Fraction)));
    }

    [Fact]
    public async Task Copies_are_kept_when_the_kept_copy_changed()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var keep = temp.File($"{name}.txt", 10);
        var copy = temp.File($"{name} (1).txt", 10);
        var root = await ScanAsync(temp.Root);
        var item = new CleanupItem($"1 copy of {name}.txt", [Find(root, $"{name} (1).txt")], 10) { Keep = Find(root, $"{name}.txt") };
        File.AppendAllText(keep, "edited");

        var outcomes = await RunAsync(new CleanupPlan([item], CleanupDestination.RecycleBin, null), new CleanupLog(logs.Root));

        Assert.Equal([OutcomeKind.SkippedKeptCopyChanged], outcomes.Select(o => o.Kind));
        Assert.True(File.Exists(copy));
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    private sealed class CancelAfterFirst(CancellationTokenSource cancel) : IProgress<CleanupProgress>
    {
        public void Report(CleanupProgress value)
        {
            if (value.Done == 1)
            {
                cancel.Cancel();
            }
        }
    }
}
