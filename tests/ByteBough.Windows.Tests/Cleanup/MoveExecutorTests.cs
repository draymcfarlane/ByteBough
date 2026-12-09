using System.Collections.Concurrent;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Scanning;
using ByteBough.Windows.Cleanup;
using static ByteBough.Windows.Tests.Cleanup.TestTree;

namespace ByteBough.Windows.Tests.Cleanup;

// Every move here stays inside %TEMP%\ByteBough.Tests. A fake IVolumeInfo makes the "Moved" folder look like
// another drive, so the copy path runs on one disk. Real_second_drive_move is the one real cross-drive test (CI).
public class MoveExecutorTests
{
    private static readonly CleanupLock TestsOnly = CleanupLock.Development(@"C:\nowhere", Path.GetTempPath());

    private static Task<IReadOnlyList<ItemOutcome>> RunAsync(CleanupPlan plan, CleanupLog log, IVolumeInfo? volumes = null,
        CleanupLock? cleanupLock = null, IProgress<CleanupProgress>? progress = null, CancellationTokenSource? cancel = null) =>
        new MoveExecutor(volumes ?? new VolumeInfo(), cleanupLock ?? TestsOnly, log)
            .RunAsync(plan, progress ?? new Progress<CleanupProgress>(), cancel?.Token ?? TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

    private static CleanupPlan MovePlan(ScanNode root, string folder, params string[] relativePaths) =>
        Plan(root, relativePaths) with { Destination = CleanupDestination.Folder, Folder = folder };

    [Fact]
    public async Task Same_drive_move_is_a_rename()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var file = temp.File($"{name}.txt", 10);
        temp.File($@"{name}-folder\inside.txt", 20);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);

        IReadOnlyList<ItemOutcome> outcomes;
        // Open so others may rename it but not read it: a rename works, a copy would fail.
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Delete))
        {
            outcomes = await RunAsync(MovePlan(root, moved, $"{name}.txt", $"{name}-folder"), new CleanupLog(logs.Root));
        }

        Assert.Equal([OutcomeKind.Moved, OutcomeKind.Moved], outcomes.Select(o => o.Kind));
        Assert.Equal([Path.Combine(moved, $"{name}.txt"), Path.Combine(moved, $"{name}-folder")], outcomes.Select(o => o.NewPath));
        Assert.False(File.Exists(file));
        Assert.False(Directory.Exists(temp.PathOf($"{name}-folder")));
        Assert.Equal(10, new FileInfo(Path.Combine(moved, $"{name}.txt")).Length);
        Assert.Equal(20, new FileInfo(Path.Combine(moved, $"{name}-folder", "inside.txt")).Length);
    }

    // Removing originals is the one permanent delete, so it removes exactly what was copied: something added
    // or changed after the copy was checked has no copy, and stays.
    [Fact]
    public void Removing_an_original_deletes_only_what_was_copied()
    {
        using var temp = new TempFolder();
        var name = TestName();
        var copied = temp.File($@"{name}\copied.txt", 10);
        var readOnly = temp.File($@"{name}\sub\read-only.txt", 5);
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        var changed = temp.File($@"{name}\sub\changed.txt", 20);
        var snapshot = MoveExecutor.Snapshot(temp.PathOf(name));

        var added = temp.File($@"{name}\sub\added-later.txt", 30);
        File.AppendAllText(changed, "more");

        Assert.False(MoveExecutor.RemoveCopied(temp.PathOf(name), snapshot));
        Assert.False(File.Exists(copied));
        Assert.False(File.Exists(readOnly));
        Assert.True(File.Exists(added));
        Assert.True(File.Exists(changed));
        Assert.Equal(24, new FileInfo(changed).Length);
    }

    [Fact]
    public void Removing_an_unchanged_original_removes_all_of_it()
    {
        using var temp = new TempFolder();
        var name = TestName();
        temp.File($@"{name}\a.txt", 10);
        temp.File($@"{name}\empty\deeper\b.txt", 20);
        Directory.CreateDirectory(temp.PathOf($@"{name}\empty-folder"));
        var file = temp.File($"{name}.txt", 7);
        var folderSnapshot = MoveExecutor.Snapshot(temp.PathOf(name));
        var fileSnapshot = MoveExecutor.Snapshot(file);

        Assert.True(MoveExecutor.RemoveCopied(temp.PathOf(name), folderSnapshot));
        Assert.True(MoveExecutor.RemoveCopied(file, fileSnapshot));
        Assert.False(Directory.Exists(temp.PathOf(name)));
        Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Name_clash_gets_a_number_and_nothing_is_overwritten(bool otherDrive)
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}.txt", 10);
        temp.File($@"{name}-folder\inside.txt", 20);
        var moved = temp.Folder("Moved");
        temp.File($@"Moved\{name}.txt", 3);
        temp.File($@"Moved\{name} (2).txt", 4);
        temp.File($@"Moved\{name}-folder\other.txt", 5);
        var root = await ScanAsync(temp.Root);

        var outcomes = await RunAsync(MovePlan(root, moved, $"{name}.txt", $"{name}-folder"), new CleanupLog(logs.Root),
            otherDrive ? new OtherDrive(long.MaxValue, moved) : null);

        Assert.Equal([OutcomeKind.Moved, OutcomeKind.Moved], outcomes.Select(o => o.Kind));
        Assert.Equal([Path.Combine(moved, $"{name} (3).txt"), Path.Combine(moved, $"{name}-folder (2)")], outcomes.Select(o => o.NewPath));
        Assert.Equal(3, new FileInfo(Path.Combine(moved, $"{name}.txt")).Length);
        Assert.Equal(4, new FileInfo(Path.Combine(moved, $"{name} (2).txt")).Length);
        Assert.Equal(10, new FileInfo(Path.Combine(moved, $"{name} (3).txt")).Length);
        Assert.Equal(["other.txt"], Directory.GetFiles(Path.Combine(moved, $"{name}-folder")).Select(Path.GetFileName));
        Assert.Equal(20, new FileInfo(Path.Combine(moved, $"{name}-folder (2)", "inside.txt")).Length);
    }

    [Fact]
    public async Task Cross_drive_move_copies_then_removes_originals()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var file = temp.File($"{name}.txt", 10);
        var folder = temp.Folder($"{name}-folder");
        temp.File($@"{name}-folder\inside.txt", 20);
        temp.File($@"{name}-folder\sub\deeper.txt", 30);
        temp.Folder($@"{name}-folder\empty");
        var written = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetCreationTimeUtc(file, written.AddDays(-1));
        File.SetLastWriteTimeUtc(file, written);
        Directory.SetLastWriteTimeUtc(folder, written);
        File.SetAttributes(file, FileAttributes.ReadOnly | FileAttributes.Archive);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);

        var outcomes = await RunAsync(MovePlan(root, moved, $"{name}.txt", $"{name}-folder"), new CleanupLog(logs.Root),
            new OtherDrive(long.MaxValue, moved));

        var copy = Path.Combine(moved, $"{name}.txt");
        var folderCopy = Path.Combine(moved, $"{name}-folder");
        try
        {
            Assert.Equal([OutcomeKind.Moved, OutcomeKind.Moved], outcomes.Select(o => o.Kind));
            Assert.Equal([copy, folderCopy], outcomes.Select(o => o.NewPath));
            Assert.False(File.Exists(file));
            Assert.False(Directory.Exists(folder));
            Assert.Equal(10, new FileInfo(copy).Length);
            Assert.Equal(20, new FileInfo(Path.Combine(folderCopy, "inside.txt")).Length);
            Assert.Equal(30, new FileInfo(Path.Combine(folderCopy, "sub", "deeper.txt")).Length);
            Assert.True(Directory.Exists(Path.Combine(folderCopy, "empty")));
            Assert.Equal(written.AddDays(-1), File.GetCreationTimeUtc(copy));
            Assert.Equal(written, File.GetLastWriteTimeUtc(copy));
            Assert.Equal(written, Directory.GetLastWriteTimeUtc(folderCopy));
            Assert.Equal(FileAttributes.ReadOnly | FileAttributes.Archive, File.GetAttributes(copy));
        }
        finally
        {
            if (File.Exists(copy))
            {
                File.SetAttributes(copy, FileAttributes.Normal);
            }
        }
    }

    [Fact]
    public async Task If_one_copy_fails_no_original_is_removed()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var first = temp.File($"{name}-a.txt", 10);
        var locked = temp.File($@"{name}-folder\locked.txt", 20);
        var fine = temp.File($@"{name}-folder\fine.txt", 5);
        var last = temp.File($"{name}-c.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);

        IReadOnlyList<ItemOutcome> outcomes;
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            outcomes = await RunAsync(MovePlan(root, moved, $"{name}-a.txt", $"{name}-folder", $"{name}-c.txt"),
                new CleanupLog(logs.Root), new OtherDrive(long.MaxValue, moved));
        }

        Assert.Equal([OutcomeKind.CopiedOriginalKept, OutcomeKind.Failed, OutcomeKind.Cancelled], outcomes.Select(o => o.Kind));
        Assert.All([first, locked, fine, last], path => Assert.True(File.Exists(path)));
        Assert.Equal(Path.Combine(moved, $"{name}-a.txt"), outcomes[0].NewPath);
        Assert.True(File.Exists(Path.Combine(moved, $"{name}-a.txt")));
        Assert.False(File.Exists(Path.Combine(moved, $"{name}-c.txt"))); // copying stopped at the failure
        Assert.False(Directory.Exists(Path.Combine(moved, $"{name}-folder"))); // the half copy isn't left behind
        Assert.Null(outcomes[1].NewPath);
        Assert.Contains("locked.txt", outcomes[1].Detail);
    }

    [Fact]
    public async Task Original_changed_after_its_copy_is_kept()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var first = temp.File($"{name}-1.txt", 10);
        var second = temp.File($"{name}-2.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);

        // The first file is copied, then edited while the second one is being moved.
        var outcomes = await RunAsync(MovePlan(root, moved, $"{name}-1.txt", $"{name}-2.txt"), new CleanupLog(logs.Root),
            new OtherDrive(long.MaxValue, moved), progress: new OnSecond(() => File.AppendAllText(first, "edited")));

        Assert.Equal([OutcomeKind.CopiedOriginalKept, OutcomeKind.Moved], outcomes.Select(o => o.Kind));
        Assert.Equal(16, new FileInfo(first).Length);
        Assert.Equal(10, new FileInfo(Path.Combine(moved, $"{name}-1.txt")).Length);
        Assert.False(File.Exists(second));
    }

    [Fact]
    public async Task Not_enough_space_is_caught_before_anything_moves()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}-a.txt", 5000);
        temp.File($"{name}-b.txt", 5000);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        var plan = MovePlan(root, moved, $"{name}-a.txt", $"{name}-b.txt");

        var outcomes = await RunAsync(plan, new CleanupLog(logs.Root), new OtherDrive(6000, moved));

        Assert.Equal([OutcomeKind.Failed, OutcomeKind.Failed], outcomes.Select(o => o.Kind));
        var needed = plan.Items.SelectMany(i => i.Nodes).Sum(n => Math.Max(n.SizeOnDisk, n.LogicalSize)); // a copy needs at least its length
        Assert.True(needed >= 10000);
        Assert.All(outcomes, o => Assert.Equal(CleanupWording.NotEnoughSpace(moved, needed), o.Detail));
        Assert.True(File.Exists(temp.PathOf($"{name}-a.txt")));
        Assert.True(File.Exists(temp.PathOf($"{name}-b.txt")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(moved));
    }

    [Fact]
    public async Task Prechecks_flag_not_enough_space_only_for_copies()
    {
        using var temp = new TempFolder();
        var name = TestName();
        temp.File($"{name}-copy.txt", 5000);
        temp.File($@"Near\{name}-rename.txt", 5000);
        temp.File($"{name}-gone.txt", 5000);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        var plan = MovePlan(root, moved, $"{name}-copy.txt", $@"Near\{name}-rename.txt", $"{name}-gone.txt");
        File.Delete(temp.PathOf($"{name}-gone.txt"));

        var tight = new MovePrechecks(new OtherDrive(4000, moved, temp.PathOf("Near"))).Check(plan);
        var roomy = new MovePrechecks(new OtherDrive(100_000, moved, temp.PathOf("Near"))).Check(plan);

        Assert.Equal([PrecheckProblem.NotEnoughSpace, PrecheckProblem.None, PrecheckProblem.Gone], tight.Select(p => p.Problem));
        Assert.Equal([PrecheckProblem.None, PrecheckProblem.None, PrecheckProblem.Gone], roomy.Select(p => p.Problem));
    }

    [Fact]
    public async Task Missing_item_is_not_found_and_the_rest_still_move()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var gone = temp.File($"{name}-gone.txt", 10);
        var file = temp.File($"{name}.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        File.Delete(gone);

        var outcomes = await RunAsync(MovePlan(root, moved, $"{name}-gone.txt", $"{name}.txt"), new CleanupLog(logs.Root),
            new OtherDrive(long.MaxValue, moved));

        Assert.Equal([OutcomeKind.NotFound, OutcomeKind.Moved], outcomes.Select(o => o.Kind));
        Assert.False(File.Exists(file));
        Assert.True(File.Exists(Path.Combine(moved, $"{name}.txt")));
    }

    [Fact]
    public async Task Path_outside_the_lock_is_blocked_and_untouched()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var outside = temp.File($"{name}.txt", 10);
        var inside = temp.File($@"profile\ByteBough-Playground\{name}.txt", 10);
        var moved = temp.Folder(@"profile\ByteBough-Playground\Moved");
        var root = await ScanAsync(temp.Root);
        var playgroundOnly = CleanupLock.Development(temp.PathOf("profile"), @"C:\nowhere");

        var outcomes = await RunAsync(MovePlan(root, moved, $"{name}.txt", $@"profile\ByteBough-Playground\{name}.txt"),
            new CleanupLog(logs.Root), cleanupLock: playgroundOnly);

        Assert.Equal([OutcomeKind.Blocked, OutcomeKind.Moved], outcomes.Select(o => o.Kind));
        Assert.True(File.Exists(outside));
        Assert.False(File.Exists(inside));
    }

    [Fact]
    public async Task Folder_outside_the_lock_blocks_everything()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var file = temp.File($@"profile\ByteBough-Playground\{name}.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        var playgroundOnly = CleanupLock.Development(temp.PathOf("profile"), @"C:\nowhere");

        var outcome = Assert.Single(await RunAsync(MovePlan(root, moved, $@"profile\ByteBough-Playground\{name}.txt"),
            new CleanupLog(logs.Root), cleanupLock: playgroundOnly));

        Assert.Equal(OutcomeKind.Blocked, outcome.Kind);
        Assert.True(File.Exists(file));
        Assert.Empty(Directory.EnumerateFileSystemEntries(moved));
    }

    [Fact]
    public async Task Item_that_can_no_longer_be_ticked_is_left_alone()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var file = temp.File($"{name}.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root, node => node.Name.StartsWith("bytebough-test-", StringComparison.Ordinal) ? SystemItem : Yours);

        var outcome = Assert.Single(await RunAsync(MovePlan(root, moved, $"{name}.txt"), new CleanupLog(logs.Root)));

        Assert.Equal(OutcomeKind.Failed, outcome.Kind);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task Cancel_keeps_every_original()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var first = temp.File($"{name}-1.txt", 10);
        var second = temp.File($"{name}-2.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        using var cancel = new CancellationTokenSource();

        var outcomes = await RunAsync(MovePlan(root, moved, $"{name}-1.txt", $"{name}-2.txt"), new CleanupLog(logs.Root),
            new OtherDrive(long.MaxValue, moved), progress: new CancelAfterFirst(cancel), cancel: cancel);

        Assert.Equal([OutcomeKind.CopiedOriginalKept, OutcomeKind.Cancelled], outcomes.Select(o => o.Kind));
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
    }

    [Fact]
    public async Task Every_outcome_is_logged()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var gone = temp.File($"{name}-gone.txt", 10);
        var file = temp.File($"{name}.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        File.Delete(gone);
        var log = new CleanupLog(logs.Root);

        var plan = MovePlan(root, moved, $"{name}-gone.txt", $"{name}.txt");

        await RunAsync(plan, log, new OtherDrive(long.MaxValue, moved));

        var entries = log.ReadAll();
        Assert.Equal(["NotFound", "Moved"], entries.Select(e => e.Result));
        Assert.All(entries, e => Assert.Equal("move", e.Action));
        Assert.Equal([gone, file], entries.Select(e => e.Path));
        Assert.Equal([null, Path.Combine(moved, $"{name}.txt")], entries.Select(e => e.To));
        Assert.All(entries, e => Assert.Equal(plan.Batch, e.Batch));
        Assert.Equal([$"{name}-gone.txt", $"{name}.txt"], entries.Select(e => e.Title));
        Assert.All(entries, e => Assert.Equal(moved, e.Folder));
    }

    [Fact]
    public async Task Nothing_moves_when_the_log_cant_be_written()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var file = temp.File($"{name}.txt", 10);
        var moved = temp.Folder("Moved");
        var notAFolder = logs.File("not-a-folder", 1);
        var root = await ScanAsync(temp.Root);

        var outcome = Assert.Single(await RunAsync(MovePlan(root, moved, $"{name}.txt"), new CleanupLog(notAFolder)));

        Assert.Equal(OutcomeKind.Cancelled, outcome.Kind);
        Assert.True(File.Exists(file));
        Assert.Empty(Directory.EnumerateFileSystemEntries(moved));
    }

    /// <summary>
    /// Moves to another real drive. Runs only when BYTEBOUGH_TEST_SECOND_DRIVE names a folder on one (CI sets
    /// D:\bb-tests); it never runs on a PC that doesn't set it. Moves go to its ByteBough-Playground\move-… folder.
    /// </summary>
    [Fact]
    public async Task Real_second_drive_move()
    {
        var secondDrive = Environment.GetEnvironmentVariable("BYTEBOUGH_TEST_SECOND_DRIVE");
        Assert.SkipWhen(string.IsNullOrEmpty(secondDrive), "BYTEBOUGH_TEST_SECOND_DRIVE isn't set.");

        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var file = temp.File($"{name}.txt", 10);
        temp.File($@"{name}-folder\inside.txt", 20);
        var moved = Directory.CreateDirectory(Path.Combine(secondDrive, "ByteBough-Playground", "move-" + Guid.NewGuid().ToString("N")[..8])).FullName;
        var volumes = new VolumeInfo();
        Assert.NotEqual(volumes.VolumeId(temp.Root), volumes.VolumeId(moved));
        var root = await ScanAsync(temp.Root);

        try
        {
            var outcomes = await RunAsync(MovePlan(root, moved, $"{name}.txt", $"{name}-folder"), new CleanupLog(logs.Root),
                volumes, CleanupLock.Development(secondDrive, Path.GetTempPath()));

            Assert.Equal([OutcomeKind.Moved, OutcomeKind.Moved], outcomes.Select(o => o.Kind));
            Assert.False(File.Exists(file));
            Assert.Equal(10, new FileInfo(Path.Combine(moved, $"{name}.txt")).Length);
            Assert.Equal(20, new FileInfo(Path.Combine(moved, $"{name}-folder", "inside.txt")).Length);
        }
        finally
        {
            Directory.Delete(moved, recursive: true);
        }
    }

    /// <summary>Pretends the given folders are on another drive, with this much free space there.</summary>
    // ---- Task 10: clean-up leftovers from Phase 2 ----

    [Fact]
    public async Task A_cancel_during_the_last_copy_keeps_every_original()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var first = temp.File($"{name}-1.txt", 10);
        var last = temp.File($"{name}-2.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        using var cancel = new CancellationTokenSource();

        // The cancel comes after the last item was checked, while it's copied: the run only sees it when every copy
        // is done ("Moving 2 of 2"), just before the originals would go.
        var outcomes = await RunAsync(MovePlan(root, moved, $"{name}-1.txt", $"{name}-2.txt"), new CleanupLog(logs.Root),
            new OtherDrive(long.MaxValue, moved), progress: new OnReport(p => p.Done == p.Total, cancel.Cancel), cancel: cancel);

        Assert.Equal([OutcomeKind.CopiedOriginalKept, OutcomeKind.CopiedOriginalKept], outcomes.Select(o => o.Kind));
        Assert.All(outcomes, o => Assert.Equal("The move was cancelled, so every original was kept.", o.Detail));
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(last));
        Assert.True(File.Exists(Path.Combine(moved, $"{name}-2.txt")));
    }

    [Fact]
    public async Task Progress_counts_items()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}-a1.txt", 10);
        temp.File($"{name}-a2.txt", 10);
        temp.File($"{name}-b.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        var a = new CleanupItem("row a", [Find(root, $"{name}-a1.txt"), Find(root, $"{name}-a2.txt")], 20);
        var b = new CleanupItem("row b", [Find(root, $"{name}-b.txt")], 10);
        var progress = new ProgressLog();

        await RunAsync(new CleanupPlan([a, b], CleanupDestination.Folder, moved), new CleanupLog(logs.Root), progress: progress);

        // "Move 2 items" is followed by "Moving 1 of 2", "Moving 2 of 2": rows, not paths. The bar moves by paths,
        // so a row of hundreds of files doesn't leave it standing still.
        Assert.All(progress.Reports, r => Assert.Equal(2, r.Total));
        Assert.Equal([(0, "row a", 0.0), (0, "row a", 1.0 / 3), (1, "row b", 2.0 / 3), (2, "", 1.0)],
            progress.Reports.Select(r => (r.Done, r.CurrentTitle, r.Fraction)));
    }

    [Fact]
    public async Task An_unexpected_error_fails_only_that_item()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}-1.txt", 10);
        var second = temp.File($"{name}-2.txt", 10);
        temp.File($"{name}-3.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);

        var outcomes = await RunAsync(MovePlan(root, moved, $"{name}-1.txt", $"{name}-2.txt", $"{name}-3.txt"), new CleanupLog(logs.Root),
            new ThrowsFor(second));

        Assert.Equal([OutcomeKind.Moved, OutcomeKind.Failed, OutcomeKind.Moved], outcomes.Select(o => o.Kind));
        Assert.Equal(ThrowsFor.Message, outcomes[1].Detail);
        Assert.True(File.Exists(second));
        Assert.Equal(3, File.ReadAllLines(Path.Combine(logs.Root, "cleanup-log.jsonl")).Length);
    }

    [Fact]
    public async Task A_copy_has_a_temporary_name_until_it_is_checked()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}.txt", 10);
        temp.File($@"{name}-folder\inside.txt", 20);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        var renames = new ConcurrentQueue<(string From, string To)>();
        using var watcher = new FileSystemWatcher(moved) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
        watcher.Renamed += (_, e) => renames.Enqueue((e.OldName!, e.Name!));
        watcher.EnableRaisingEvents = true;

        var outcomes = await RunAsync(MovePlan(root, moved, $"{name}.txt", $"{name}-folder"), new CleanupLog(logs.Root),
            new OtherDrive(long.MaxValue, moved));
        for (var waited = 0; renames.Count < 2 && waited < 5000; waited += 50)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.Equal([OutcomeKind.Moved, OutcomeKind.Moved], outcomes.Select(o => o.Kind));
        Assert.Equal([($"{name}.txt.bytebough-partial", $"{name}.txt"), ($"{name}-folder.bytebough-partial", $"{name}-folder")], renames);
        Assert.Equal([$"{name}-folder", $"{name}.txt"], Directory.GetFileSystemEntries(moved).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task Renaming_a_folder_with_an_open_file_is_in_use()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var inside = temp.File($@"{name}-folder\open.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);

        IReadOnlyList<ItemOutcome> outcomes;
        using (new FileStream(inside, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            outcomes = await RunAsync(MovePlan(root, moved, $"{name}-folder"), new CleanupLog(logs.Root));
        }

        Assert.Equal([OutcomeKind.InUse], outcomes.Select(o => o.Kind));
        Assert.True(File.Exists(inside));
    }

    [Fact]
    public async Task Not_enough_space_text_uses_the_checked_size()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        temp.File($"{name}-a.txt", 5000);
        var b = temp.File($"{name}-b.txt", 5000);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        var nodes = new[] { Find(root, $"{name}-a.txt"), Find(root, $"{name}-b.txt") };
        var plan = new CleanupPlan([new CleanupItem("row", nodes, nodes.Sum(n => n.SizeOnDisk))], CleanupDestination.Folder, moved);
        var volumes = new OtherDrive(100, moved);
        File.Delete(b); // gone since the scan, so it needs no room

        var prechecks = new MovePrechecks(volumes).Check(plan);
        var outcomes = await RunAsync(plan, new CleanupLog(logs.Root), volumes);

        Assert.Equal(PrecheckProblem.NotEnoughSpace, Assert.Single(prechecks).Problem);
        Assert.Equal(outcomes[0].Detail, CleanupWording.NotEnoughSpace(moved, CleanupPlanner.SpaceNeeded(prechecks)));
    }

    [Fact]
    public async Task Copying_stops_at_the_first_failure()
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var locked = temp.File($"{name}-a.txt", 10);
        var second = temp.File($"{name}-b.txt", 10);
        var third = temp.File($"{name}-c.txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);

        IReadOnlyList<ItemOutcome> outcomes;
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            outcomes = await RunAsync(MovePlan(root, moved, $"{name}-a.txt", $"{name}-b.txt", $"{name}-c.txt"),
                new CleanupLog(logs.Root), new OtherDrive(long.MaxValue, moved));
        }

        Assert.Equal([OutcomeKind.Failed, OutcomeKind.Cancelled, OutcomeKind.Cancelled], outcomes.Select(o => o.Kind));
        Assert.All(outcomes.Skip(1), o => Assert.Equal("Another item couldn't be copied, so this one wasn't moved.", o.Detail));
        Assert.Empty(Directory.EnumerateFileSystemEntries(moved));
        Assert.All([locked, second, third], path => Assert.True(File.Exists(path)));
    }

    [Theory]
    [InlineData("unchanged", OutcomeKind.Moved)]
    [InlineData("touched", OutcomeKind.SkippedKeptCopyChanged)]
    [InlineData("grown", OutcomeKind.SkippedKeptCopyChanged)]
    [InlineData("gone", OutcomeKind.SkippedKeptCopyChanged)]
    public async Task Copies_are_kept_when_the_kept_copy_changed(string kept, OutcomeKind expected)
    {
        using var temp = new TempFolder();
        using var logs = new TempFolder();
        var name = TestName();
        var keep = temp.File($"{name}.txt", 10);
        var copy = temp.File($"{name} (1).txt", 10);
        var moved = temp.Folder("Moved");
        var root = await ScanAsync(temp.Root);
        var item = new CleanupItem($"1 copy of {name}.txt", [Find(root, $"{name} (1).txt")], 10) { Keep = Find(root, $"{name}.txt") };
        switch (kept)
        {
            case "touched": File.SetLastWriteTimeUtc(keep, File.GetLastWriteTimeUtc(keep).AddMinutes(-5)); break;
            case "grown": File.AppendAllText(keep, "edited"); break;
            case "gone": File.Delete(keep); break;
        }

        var outcomes = await RunAsync(new CleanupPlan([item], CleanupDestination.Folder, moved), new CleanupLog(logs.Root));

        Assert.Equal([expected], outcomes.Select(o => o.Kind));
        Assert.Equal(expected != OutcomeKind.Moved, File.Exists(copy));
    }

    private sealed class OtherDrive(long freeBytes, params string[] otherDriveFolders) : IVolumeInfo
    {
        public string? VolumeId(string path) =>
            otherDriveFolders.Any(f => path.Equals(f, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(f + @"\", StringComparison.OrdinalIgnoreCase))
                ? "{other}"
                : "{this}";

        public long FreeBytes(string folder) => freeBytes;

        public bool IsNetwork(string path) => false;

        public bool IsRemovable(string path) => false;

        public RecycleBinLimits? RecycleBin(string volumeId) => null;
    }

    /// <summary>Everything is on one drive, but asking which drive <paramref name="path"/> is on fails unexpectedly.</summary>
    private sealed class ThrowsFor(string path) : IVolumeInfo
    {
        public const string Message = "Something unexpected went wrong.";

        public string? VolumeId(string asked) =>
            string.Equals(asked, path, StringComparison.OrdinalIgnoreCase) ? throw new InvalidOperationException(Message) : "{this}";

        public long FreeBytes(string folder) => long.MaxValue;

        public bool IsNetwork(string asked) => false;

        public bool IsRemovable(string asked) => false;

        public RecycleBinLimits? RecycleBin(string volumeId) => null;
    }

    private sealed class OnSecond(Action action) : IProgress<CleanupProgress>
    {
        public void Report(CleanupProgress value)
        {
            if (value.Done == 1 && value.Total > 1)
            {
                action();
            }
        }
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
