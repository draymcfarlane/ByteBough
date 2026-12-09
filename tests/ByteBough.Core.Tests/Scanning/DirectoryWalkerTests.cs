using ByteBough.Core.Explorer;
using ByteBough.Core.Labels;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Scanning;

public class DirectoryWalkerTests
{
    private const long KB = 1024;
    private const long MB = 1024 * 1024;
    private const long GB = 1024 * MB;

    [Fact]
    public async Task Rolls_up_sizes_and_counts_to_every_ancestor()
    {
        var drive = new FakeDrive().File(@"a\b\one.bin", 1 * MB).File(@"a\two.bin", 2 * MB);

        var session = await ScanAsync(drive);

        var a = Find(session.Root, "a");
        Assert.Equal(3 * MB, a.SizeOnDisk);
        Assert.Equal(1 * MB, Find(session.Root, @"a\b").SizeOnDisk);
        Assert.Equal(3 * MB, session.Root.SizeOnDisk);
        Assert.Equal(2, session.Root.FileCount);
        Assert.Equal(2, session.Root.FolderCount);
        Assert.Equal(1, a.FolderCount);
    }

    [Fact]
    public async Task Last_access_is_kept_from_the_listing()
    {
        var written = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var opened = new DateTime(2026, 6, 7, 8, 9, 10, DateTimeKind.Utc);
        var drive = new FakeDrive().File(@"a\report.docx", 1 * MB, lastWriteUtc: written, lastAccessUtc: opened);

        var session = await ScanAsync(drive);

        var file = Find(session.Root, @"a\report.docx");
        Assert.Equal(written, file.LastWriteUtc);
        Assert.Equal(opened, file.LastAccessUtc);
    }

    [Fact]
    public async Task Progress_reports_what_was_found()
    {
        var drive = new FakeDrive().File(@"a\b\one.bin", 1 * MB).File(@"a\two.bin", 2 * MB);

        var session = await ScanAsync(drive);

        var progress = session.GetProgress();
        Assert.Equal(2, progress.Files);
        Assert.Equal(2, progress.Folders);
        Assert.Equal(3 * MB, progress.BytesFound);
        Assert.Equal(0, progress.UnreadableFolders);
    }

    [Fact]
    public async Task Size_on_disk_is_allocated_size_and_logical_size_is_kept()
    {
        var drive = new FakeDrive().File("small.txt", size: 4096, logicalSize: 100);

        var session = await ScanAsync(drive);

        var file = Find(session.Root, "small.txt");
        Assert.Equal(4096, file.SizeOnDisk);
        Assert.Equal(100, file.LogicalSize);
        Assert.Equal(4096, session.Root.SizeOnDisk);
        Assert.Equal(100, session.Root.LogicalSize);
    }

    [Fact]
    public async Task Online_only_cloud_file_counts_zero_on_disk()
    {
        var drive = new FakeDrive().CloudFile(@"Users\you\OneDrive\movie.mp4", logicalSize: 2 * GB);

        var session = await ScanAsync(drive);

        var file = Find(session.Root, @"Users\you\OneDrive\movie.mp4");
        Assert.Equal(0, file.SizeOnDisk);
        Assert.Equal(2 * GB, file.LogicalSize);
        Assert.Equal(0, session.Root.SizeOnDisk);
    }

    [Fact]
    public async Task Cloud_folder_is_scanned()
    {
        var drive = new FakeDrive().CloudFolder("OneDrive").File(@"OneDrive\doc.txt", 4096);

        var session = await ScanAsync(drive);

        Assert.Single(Find(session.Root, "OneDrive").Children);
        Assert.Equal(4096, session.Root.SizeOnDisk);
    }

    [Fact]
    public async Task Hard_linked_file_is_counted_once()
    {
        var drive = new FakeDrive()
            .File(@"Windows\WinSxS\a.dll", 4 * MB)
            .HardLink(@"Windows\System32\a.dll", sameAs: @"Windows\WinSxS\a.dll");

        var session = await ScanAsync(drive);

        Assert.Equal(4 * MB, session.Root.SizeOnDisk);
        Assert.Equal(2, session.Root.FileCount); // both names are still listed
    }

    [Fact]
    public async Task Junction_loop_is_listed_but_not_followed()
    {
        // Like the real "Application Data" junction, which points back at its own parent.
        var drive = new FakeDrive()
            .File(@"Users\you\AppData\Local\x.bin", 1 * MB)
            .Junction(@"Users\you\AppData\Local\Application Data", target: @"Users\you\AppData\Local");

        var session = await ScanAsync(drive);

        var junction = Find(session.Root, @"Users\you\AppData\Local\Application Data");
        Assert.Empty(junction.Children);
        Assert.Equal(1 * MB, session.Root.SizeOnDisk);
    }

    [Fact]
    public async Task A_link_of_unknown_kind_is_not_entered_and_cant_be_ticked()
    {
        // Fast scan can't tell a junction from a OneDrive folder when NTFS stored the link's data outside the folder's
        // record. Its contents are unknown, so it's treated like a folder ByteBough couldn't read.
        var drive = new FakeDrive()
            .File(@"Users\you\notes.txt", 1 * KB)
            .UnknownLink(@"Users\you\OneDrive\Photos")
            .File(@"Users\you\OneDrive\Photos\a.jpg", 1 * MB);

        var session = await ScanAsync(drive);

        var photos = Find(session.Root, @"Users\you\OneDrive\Photos");
        Assert.Empty(photos.Children);
        Assert.True(photos.CouldNotRead);
        Assert.True(Find(session.Root, @"Users\you\OneDrive").HoldsUnreadable);
        Assert.False(Selection.CanSelect(photos));
        Assert.False(Selection.CanSelect(Find(session.Root, @"Users\you\OneDrive")));
    }

    [Fact]
    public async Task A_bind_link_to_a_folder_above_it_is_listed_but_not_entered_and_cant_be_ticked()
    {
        // Seen on Windows 11: an app package's LocalCache shows AppData itself (same folder ID, no reparse point),
        // so walking into it would count AppData twice; ticking it could clean AppData through the link.
        var drive = new FakeDrive()
            .File(@"Users\you\AppData\Local\big.bin", 1 * MB)
            .File(@"Users\you\AppData\Local\Packages\App\Settings\settings.dat", 1 * KB)
            .BindLink(@"Users\you\AppData\Local\Packages\App\LocalCache", target: @"Users\you\AppData");

        var session = await ScanAsync(drive);

        var link = Find(session.Root, @"Users\you\AppData\Local\Packages\App\LocalCache");
        Assert.Empty(link.Children);
        Assert.False(link.CouldNotRead);
        Assert.Equal(0, session.GetProgress().UnreadableFolders);
        Assert.Equal((2L, 8L), (session.Root.FileCount, session.Root.FolderCount));
        Assert.Equal(1 * MB + 1 * KB, session.Root.SizeOnDisk);
        Assert.Equal((LabelKind.System, "Linked folder", false), (link.Label.Kind, link.Label.Chip, link.Label.Selectable));
        Assert.Contains(@"C:\Users\you\AppData", link.Label.Reason);
        Assert.False(Selection.CanSelect(link));
        Assert.False(Selection.CanSelect(Find(session.Root, @"Users\you\AppData\Local\Packages\App")));
    }

    private const string NotScannedWhy = "You chose never to scan this folder. You can change this in Settings → Scanning.";

    [Fact]
    public async Task A_folder_you_never_scan_is_listed_but_not_read()
    {
        var drive = new FakeDrive()
            .File(@"Users\you\Videos\film.mkv", 4 * GB)
            .File(@"Users\you\Videos\Clips\clip.mp4", 1 * GB)
            .File(@"Users\you\notes.txt", 1 * KB);

        var session = await ScanAsync(drive, neverScan: [@"C:\Users\you\Videos"]);

        var videos = Find(session.Root, @"Users\you\Videos");
        Assert.Equal(0, drive.ReadsOf(@"Users\you\Videos"));
        Assert.Equal(0, drive.ReadsOf(@"Users\you\Videos\Clips"));
        Assert.Equal(1, drive.ReadsOf(@"Users\you"));
        Assert.True(videos.NotScanned);
        Assert.Empty(videos.Children);
        Assert.Equal(0, videos.SizeOnDisk);
        Assert.Equal((LabelKind.NotScanned, "Not scanned", false), (videos.Label.Kind, videos.Label.Chip, videos.Label.Selectable));
        Assert.Equal(NotScannedWhy, videos.Label.Reason);
        Assert.Equal(1 * KB, session.Root.SizeOnDisk);
        Assert.Equal((1L, 3L), (session.Root.FileCount, session.Root.FolderCount)); // Users, you, Videos
        Assert.True(Find(session.Root, @"Users\you").HoldsNotScanned);
        Assert.True(Find(session.Root, "Users").HoldsNotScanned);
        Assert.True(session.Root.HoldsNotScanned);
        Assert.False(videos.HoldsNotScanned);
    }

    [Fact]
    public async Task Scanning_a_never_scan_folder_itself_reads_it()
    {
        var drive = new FakeDrive().File(@"Users\you\Videos\film.mkv", 4 * GB);
        var walker = new DirectoryWalker(drive, new StubLabeler());

        var session = walker.Start(new ScanRequest(@"C:\Users\you\Videos", null, 4) { NeverScan = [@"C:\Users\you\Videos"] },
            CancellationToken.None);
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(1, drive.ReadsOf(@"Users\you\Videos"));
        Assert.False(session.Root.NotScanned);
        Assert.False(session.Root.HoldsNotScanned);
        Assert.Equal(4 * GB, session.Root.SizeOnDisk);
        Assert.Single(session.Root.Children);
    }

    [Fact]
    public async Task Never_scan_paths_match_without_case_or_trailing_slash()
    {
        var drive = new FakeDrive()
            .File(@"Users\you\Videos\film.mkv", 4 * GB)
            .File(@"Users\you\Videos2\other.mkv", 2 * GB)
            .File(@"Users\you\Vid\short.mkv", 1 * GB);

        var session = await ScanAsync(drive, neverScan: [@"c:\users\YOU\videos\"]);

        Assert.True(Find(session.Root, @"Users\you\Videos").NotScanned);
        Assert.False(Find(session.Root, @"Users\you\Videos2").NotScanned);
        Assert.False(Find(session.Root, @"Users\you\Vid").NotScanned);
        Assert.Equal(3 * GB, session.Root.SizeOnDisk);
    }

    [Fact]
    public async Task The_unread_space_row_mentions_skipped_folders()
    {
        var drive = new FakeDrive().File(@"Users\you\Videos\film.mkv", 4 * GB).File("a.bin", 1 * GB);

        var session = await ScanAsync(drive, expectedBytes: 6 * GB, neverScan: [@"C:\Users\you\Videos"]);

        var unreadable = Assert.Single(session.Root.Children, c => c.Kind == NodeKind.UnreadableSpace);
        Assert.Equal(5 * GB, unreadable.SizeOnDisk);
        Assert.StartsWith("Used space ByteBough couldn't list", unreadable.Label.Reason);
        Assert.EndsWith(" It also includes folders you chose never to scan.", unreadable.Label.Reason);
    }

    [Fact]
    public async Task Unreadable_folder_is_marked_and_scan_continues()
    {
        var drive = new FakeDrive().Denied("System Volume Information").File(@"Users\a.txt", 1 * MB);

        var session = await ScanAsync(drive);

        Assert.True(Find(session.Root, "System Volume Information").CouldNotRead);
        Assert.Equal(1, session.GetProgress().UnreadableFolders);
        Assert.Equal(1 * MB, session.Root.SizeOnDisk);
        Assert.Equal(ScanOutcome.Completed, await session.Completion);
    }

    [Fact]
    public async Task Folder_whose_read_throws_is_marked_unreadable()
    {
        var drive = new FakeDrive().Throws("Bad").File(@"Good\a.txt", 1 * MB);

        var session = await ScanAsync(drive);

        Assert.True(Find(session.Root, "Bad").CouldNotRead);
        Assert.Equal(1 * MB, session.Root.SizeOnDisk);
        Assert.Equal(ScanOutcome.Completed, await session.Completion);
    }

    [Fact]
    public async Task Root_and_parents_are_labeled_before_their_children()
    {
        var drive = new FakeDrive().File(@"a\b\c\d.txt", 1);
        var labeler = new ParentCheckingLabeler();

        var session = await ScanAsync(drive, labeler);

        Assert.Equal(LabelKind.YourFiles, session.Root.Label.Kind);
        Assert.Equal(0, labeler.ChildrenSeenBeforeTheirParent);
        Assert.Equal(5, labeler.Calls); // root, a, b, c, d.txt
    }

    [Fact]
    public async Task System_label_marks_ancestors_ContainsSystem()
    {
        var drive = new FakeDrive()
            .File(@"Windows\System32\kernel32.dll", 1 * MB)
            .File(@"Users\you\a.txt", 1 * MB);

        var session = await ScanAsync(drive, new StubLabeler(@"C:\Windows\System32"));

        Assert.True(session.Root.ContainsSystem);
        Assert.True(Find(session.Root, "Windows").ContainsSystem);
        Assert.False(Find(session.Root, "Users").ContainsSystem);
        Assert.False(Find(session.Root, @"Users\you").ContainsSystem);
    }

    [Fact]
    public async Task Labeled_bytes_leave_out_Unknown()
    {
        var drive = new FakeDrive().File(@"Intel\driver.bin", 3 * MB).File(@"Users\a.txt", 1 * MB);

        var session = await ScanAsync(drive, new UnknownUnderLabeler(@"C:\Intel"));

        Assert.Equal(4 * MB, session.GetProgress().BytesFound);
        Assert.Equal(1 * MB, session.GetProgress().LabeledBytes);
    }

    [Fact]
    public async Task Whole_drive_scan_adds_space_it_could_not_read()
    {
        var drive = new FakeDrive().File("a.bin", 10 * GB);

        var session = await ScanAsync(drive, expectedBytes: 15 * GB);

        var unreadable = Assert.Single(session.Root.Children, c => c.Kind == NodeKind.UnreadableSpace);
        Assert.Equal("Space ByteBough couldn't read", unreadable.Name);
        Assert.Equal(5 * GB, unreadable.SizeOnDisk);
        Assert.Equal(LabelKind.System, unreadable.Label.Kind);
        Assert.False(unreadable.Label.Selectable);
        Assert.Equal(15 * GB, session.Root.SizeOnDisk);
        Assert.Equal(10 * GB, session.GetProgress().BytesFound);
    }

    [Theory]
    [InlineData(null)]            // folder scan: nothing expected
    [InlineData(10L * 1024 * 1024 * 1024)] // everything was found
    public async Task No_unreadable_space_row_when_nothing_is_missing(long? expectedBytes)
    {
        var drive = new FakeDrive().File("a.bin", 10 * GB);

        var session = await ScanAsync(drive, expectedBytes: expectedBytes);

        Assert.DoesNotContain(session.Root.Children, c => c.Kind == NodeKind.UnreadableSpace);
    }

    [Fact]
    public async Task Cancel_stops_promptly_and_keeps_partial_tree()
    {
        var drive = new FakeDrive();
        for (int i = 0; i < 10_000; i++)
        {
            drive.File($@"f{i}\x.bin", 1 * MB);
        }

        using var cts = new CancellationTokenSource();
        drive.OnRead = count =>
        {
            if (count == 100)
            {
                cts.Cancel();
            }
        };

        var walker = new DirectoryWalker(drive, new StubLabeler());
        var session = walker.Start(new ScanRequest(drive.Root, ExpectedBytes: 100 * GB, MaxParallelism: 4), cts.Token);
        var outcome = await session.Completion.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        Assert.Equal(ScanOutcome.Cancelled, outcome);
        Assert.NotEmpty(session.Root.Children);
        Assert.True(drive.ReadCount < 10_000, $"read {drive.ReadCount} folders after cancelling");
        Assert.DoesNotContain(session.Root.Children, c => c.Kind == NodeKind.UnreadableSpace);
    }

    [Fact]
    public async Task Parallel_scan_totals_are_exact()
    {
        var drive = new FakeDrive();
        var random = new Random(42);
        long expected = 0;
        for (int i = 0; i < 2_000; i++)
        {
            for (int f = 0; f < 5; f++)
            {
                long size = random.Next(1, 1_000_000);
                expected += size;
                drive.File($@"d{i % 50}\f{i}\file{f}.bin", size);
            }
        }

        var session = await ScanAsync(drive, parallelism: 8);

        Assert.Equal(expected, session.Root.SizeOnDisk);
        Assert.Equal(10_000, session.Root.FileCount);
        Assert.Equal(2_050, session.Root.FolderCount); // 50 "d" folders + 2,000 "f" folders
    }

    [Fact]
    public async Task Labeler_bug_fails_the_scan_instead_of_hanging()
    {
        var drive = new FakeDrive().File(@"a\one.bin", 1).File(@"b\two.bin", 1);
        var walker = new DirectoryWalker(drive, new ThrowingLabeler(failOn: "one.bin"));

        var session = walker.Start(new ScanRequest(drive.Root, null, 4), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_reader_is_chosen_before_the_walk_starts()
    {
        var drive = new FakeDrive().File(@"a\b\one.bin", 1 * MB).File(@"a\two.bin", 2 * MB).Folder(@"c\empty");
        var index = new DriveIndex(drive.Root, FakeDrive.RootId, drive.IndexRecords());
        var standard = await ScanAsync(drive);
        var readsByStandard = drive.ReadCount;

        var session = DirectoryWalker.Start(new ScanRequest(drive.Root, null, 4), new StubLabeler(),
            _ => Task.FromResult(new ReaderChoice(index, ScanMethod.Fast, "Read from the drive's index.")), CancellationToken.None);
        var outcome = await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(ScanOutcome.Completed, outcome);
        Assert.Equal(ScanMethod.Fast, session.Method);
        Assert.Equal("Read from the drive's index.", session.MethodNote);
        Assert.Equal(readsByStandard, drive.ReadCount); // the fake drive itself wasn't read again: the index was
        Assert.Equal(Shape(standard.Root), Shape(session.Root));
        Assert.Equal(3 * MB, session.Root.SizeOnDisk);
    }

    [Fact]
    public async Task A_standard_scan_says_so()
    {
        var session = await ScanAsync(new FakeDrive().File("a.bin", 1 * MB));

        Assert.Equal(ScanMethod.Standard, session.Method);
        Assert.Null(session.MethodNote);
        Assert.False(session.IsPreparing);
    }

    [Fact]
    public async Task While_the_reader_is_being_chosen_the_session_says_so()
    {
        var drive = new FakeDrive().File("a.bin", 1 * MB);
        var chosen = new TaskCompletionSource<ReaderChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var session = DirectoryWalker.Start(new ScanRequest(drive.Root, null, 4), new StubLabeler(), _ =>
        {
            asked.SetResult();
            return chosen.Task;
        }, CancellationToken.None);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(session.IsPreparing);
        Assert.True(session.GetProgress().IsPreparing);
        Assert.False(session.Completion.IsCompleted);
        Assert.Equal(0, drive.ReadCount);

        chosen.SetResult(new ReaderChoice(drive, ScanMethod.Standard, null));
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(session.IsPreparing);
        Assert.False(session.GetProgress().IsPreparing);
        Assert.Equal(1 * MB, session.Root.SizeOnDisk);
    }

    [Fact]
    public async Task Cancelling_while_choosing_cancels_the_scan()
    {
        var drive = new FakeDrive().File("a.bin", 1 * MB);
        using var cancel = new CancellationTokenSource();
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var session = DirectoryWalker.Start(new ScanRequest(drive.Root, null, 4), new StubLabeler(), async ct =>
        {
            asked.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new ReaderChoice(drive, ScanMethod.Fast, null);
        }, cancel.Token);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await cancel.CancelAsync();
        var outcome = await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(ScanOutcome.Cancelled, outcome);
        Assert.False(session.IsPreparing);
        Assert.Equal(0, drive.ReadCount);
    }

    [Fact]
    public async Task A_chooser_that_throws_fails_the_scan()
    {
        var session = DirectoryWalker.Start(new ScanRequest(@"C:\", null, 4), new StubLabeler(),
            _ => throw new InvalidOperationException("the helper broke"), CancellationToken.None);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        Assert.Equal("the helper broke", error.Message);
        Assert.False(session.IsPreparing);
        Assert.False(session.IsFullyScanned);
    }

    /// <summary>Every node's path, size and counts, in name order: two scans of the same drive match exactly.</summary>
    private static List<string> Shape(ScanNode root)
    {
        var lines = new List<string>();
        Add(root, "");
        return lines;

        void Add(ScanNode node, string path)
        {
            lines.Add($"{path} {node.Kind} {node.SizeOnDisk} {node.LogicalSize} {node.FileCount} {node.FolderCount}");
            foreach (var child in node.Children.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
            {
                Add(child, path + "\\" + child.Name);
            }
        }
    }

    private static async Task<ScanSession> ScanAsync(FakeDrive drive, ILabeler? labeler = null,
        long? expectedBytes = null, int parallelism = 4, IReadOnlyList<string>? neverScan = null)
    {
        var walker = new DirectoryWalker(drive, labeler ?? new StubLabeler());
        var session = walker.Start(new ScanRequest(drive.Root, expectedBytes, parallelism) { NeverScan = neverScan ?? [] },
            CancellationToken.None);
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        return session;
    }

    private static ScanNode Find(ScanNode root, string relativePath)
    {
        var node = root;
        foreach (var name in relativePath.Split('\\'))
        {
            node = node.Children.Single(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }

    private sealed class ParentCheckingLabeler : ILabeler
    {
        private int _calls;
        private int _bad;

        public int Calls => _calls;
        public int ChildrenSeenBeforeTheirParent => _bad;

        public Label LabelFor(ScanNode node)
        {
            Interlocked.Increment(ref _calls);
            if (node.Parent is not null && node.Parent.Label.Kind != LabelKind.YourFiles)
            {
                Interlocked.Increment(ref _bad);
            }

            return StubLabeler.Yours;
        }
    }

    private sealed class ThrowingLabeler(string failOn) : ILabeler
    {
        public Label LabelFor(ScanNode node) => node.Name == failOn
            ? throw new InvalidOperationException("labeler bug")
            : StubLabeler.Yours;
    }

    private sealed class UnknownUnderLabeler(string root) : ILabeler
    {
        public Label LabelFor(ScanNode node) => WinPath.IsSameOrUnder(node.FullPath, root)
            ? new Label(LabelKind.Unknown, "Unknown", "test", Selectable: true)
            : StubLabeler.Yours;
    }
}
