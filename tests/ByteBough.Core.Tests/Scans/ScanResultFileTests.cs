using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Scans;

public class ScanResultFileTests
{
    private static readonly DateTime Scanned = new(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc);

    private static ScanResultHeader Header(string root, long? expected = null, ScanOutcome outcome = ScanOutcome.Completed) =>
        new(ScanResultFile.CurrentVersion, root, Scanned, expected, outcome);

    private static byte[] Bytes(ScanResultHeader header, ScanNode root)
    {
        using var stream = new MemoryStream();
        ScanResultFile.Write(stream, header, root);
        return stream.ToArray();
    }

    private static (ScanResultHeader Header, ScanNode Root) Read(byte[] bytes) => ScanResultFile.Read(new MemoryStream(bytes));

    [Fact]
    public async Task Round_trip_keeps_shape_names_sizes_counts_dates_and_flags()
    {
        var drive = new FakeDrive()
            .File(@"Users\you\a.txt", 4096, logicalSize: 100, lastWriteUtc: new DateTime(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc))
            .File(@"Users\you\Videos\big.mp4", 1_000_000)
            .HardLink(@"Users\you\Videos\same.mp4", @"Users\you\Videos\big.mp4")
            .File(@"Windows\system.dll", 8192, attributes: FileAttributes.System | FileAttributes.ReadOnly)
            .Folder("Empty")
            .Denied(@"Users\other");
        var original = await TestScan.RootOf(drive, expectedBytes: 5_000_000);
        var header = Header(@"C:\", 5_000_000, ScanOutcome.Cancelled);

        var (readHeader, copy) = Read(Bytes(header, original));

        Assert.Equal(header, readHeader);
        AssertSameTree(original, copy);
        Assert.True(TestScan.Find(copy, @"Users\other").CouldNotRead);
        Assert.Contains(copy.Children, c => c.Kind == NodeKind.UnreadableSpace);
    }

    [Fact]
    public async Task Version_2_round_trips_last_access()
    {
        var opened = new DateTime(2026, 6, 7, 8, 9, 10, DateTimeKind.Utc);
        var drive = new FakeDrive().File(@"a\report.docx", 4096,
            lastWriteUtc: new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc), lastAccessUtc: opened);
        var original = await TestScan.RootOf(drive);

        var (header, copy) = Read(Bytes(Header(@"C:\"), original));

        Assert.Equal(ScanResultFile.CurrentVersion, header.FormatVersion);
        Assert.Equal(opened, TestScan.Find(copy, @"a\report.docx").LastAccessUtc);
    }

    [Fact]
    public async Task Saved_results_still_block_folders_holding_an_unreadable_folder()
    {
        var drive = new FakeDrive()
            .File(@"Users\you\Documents\report.docx", 40_000)
            .Denied(@"Users\you\Locked");
        var original = await TestScan.RootOf(drive);

        var (_, copy) = Read(Bytes(Header(@"C:\"), original));

        Assert.True(TestScan.Find(copy, @"Users\you\Locked").CouldNotRead);
        Assert.True(TestScan.Find(copy, @"Users\you").HoldsUnreadable); // worked out again on load
        Assert.True(copy.HoldsUnreadable);
        Assert.False(TestScan.Find(copy, @"Users\you\Documents").HoldsUnreadable);
    }

    [Fact]
    public async Task Saved_results_keep_folders_that_were_not_scanned()
    {
        var drive = new FakeDrive()
            .File(@"Users\you\Videos\film.mkv", 4_000_000)
            .File(@"Users\you\Documents\report.docx", 40_000);
        var original = await TestScan.RootOf(drive, expectedBytes: 5_000_000, neverScan: [@"C:\Users\you\Videos"]);

        var (header, copy) = Read(Bytes(Header(@"C:\", 5_000_000), original));
        TreeLabeler.Apply(copy, new StubLabeler());

        Assert.Equal(3, header.FormatVersion);
        AssertSameTree(original, copy);
        var videos = TestScan.Find(copy, @"Users\you\Videos");
        Assert.True(videos.NotScanned);
        Assert.Equal(LabelKind.NotScanned, videos.Label.Kind);
        Assert.False(videos.Label.Selectable);
        Assert.True(TestScan.Find(copy, @"Users\you").HoldsNotScanned); // worked out again on load
        Assert.True(copy.HoldsNotScanned);
        Assert.False(TestScan.Find(copy, @"Users\you\Documents").HoldsNotScanned);
        var unreadable = Assert.Single(copy.Children, c => c.Kind == NodeKind.UnreadableSpace);
        Assert.EndsWith(" It also includes folders you chose never to scan.", unreadable.Label.Reason);
    }

    [Fact]
    public async Task Version_2_results_still_open()
    {
        var opened = new DateTime(2026, 6, 7, 8, 9, 10, DateTimeKind.Utc);
        var drive = new FakeDrive().File(@"a\report.docx", 4096, lastAccessUtc: opened).Folder("b");
        var original = await TestScan.RootOf(drive);
        using var stream = new MemoryStream();
        ScanResultFile.Write(stream, Header(@"C:\") with { FormatVersion = 2 }, original, formatVersion: 2);

        var (header, copy) = Read(stream.ToArray());

        Assert.Equal(2, header.FormatVersion);
        AssertSameTree(original, copy);
        Assert.Equal(opened, TestScan.Find(copy, @"a\report.docx").LastAccessUtc);
        Assert.False(TestScan.Find(copy, "b").NotScanned);
    }

    [Fact]
    public async Task Version_1_file_still_opens_with_last_access_equal_to_last_write()
    {
        var written = new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        var drive = new FakeDrive().File(@"a\report.docx", 4096, lastWriteUtc: written,
            lastAccessUtc: new DateTime(2026, 6, 7, 0, 0, 0, DateTimeKind.Utc));
        var original = await TestScan.RootOf(drive);
        using var stream = new MemoryStream();
        ScanResultFile.Write(stream, Header(@"C:\") with { FormatVersion = 1 }, original, formatVersion: 1);

        var (header, copy) = Read(stream.ToArray());

        Assert.Equal(1, header.FormatVersion);
        var file = TestScan.Find(copy, @"a\report.docx");
        Assert.Equal(written, file.LastWriteUtc);
        Assert.Equal(written, file.LastAccessUtc);
        Assert.Equal(4096, file.SizeOnDisk);
    }

    [Fact]
    public void Labels_are_not_saved()
    {
        var root = Chain(depth: 1);
        root.Label = StubLabeler.Sys;

        var (_, copy) = Read(Bytes(Header(@"C:\"), root));

        Assert.Same(Label.Pending, copy.Label);
    }

    [Fact]
    public async Task Odd_names_survive()
    {
        string[] names = ["naïve café ☕.txt", "ends with a dot.", "日本語のフォルダ", "sprout 🌱", " leading space", "tab\tinside"];
        var drive = new FakeDrive();
        foreach (var name in names)
        {
            drive.File($@"Odd\{name}", 10);
        }

        var original = await TestScan.RootOf(drive);

        var (_, copy) = Read(Bytes(Header(@"C:\"), original));

        Assert.Equal(names.Order(StringComparer.Ordinal), TestScan.Find(copy, "Odd").Children.Select(c => c.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Tree_10000_levels_deep_doesnt_overflow()
    {
        var root = Chain(depth: 10_000);

        var (_, copy) = Read(Bytes(Header(@"C:\"), root));

        var depth = 0;
        for (var node = copy; node.Children.Count > 0; node = node.Children[0])
        {
            depth++;
        }

        Assert.Equal(10_000, depth);
    }

    [Fact]
    public void Wrong_header_throws()
    {
        var bytes = "NOTOURS-not a scan file at all"u8.ToArray();

        Assert.False(ScanResultFile.HasOurHeader(new MemoryStream(bytes)));
        Assert.Throws<InvalidDataException>(() => Read(bytes));
    }

    [Fact]
    public void Our_file_has_our_header()
    {
        Assert.True(ScanResultFile.HasOurHeader(new MemoryStream(Bytes(Header(@"C:\"), Chain(depth: 2)))));
    }

    [Fact]
    public void Newer_version_throws()
    {
        var bytes = Bytes(Header(@"C:\"), Chain(depth: 2));
        BitConverter.TryWriteBytes(bytes.AsSpan(6, 4), ScanResultFile.CurrentVersion + 1);

        Assert.Throws<InvalidDataException>(() => Read(bytes));
    }

    [Fact]
    public async Task Truncated_file_throws()
    {
        var drive = new FakeDrive();
        for (var i = 0; i < 300; i++)
        {
            drive.File($@"Folder{i % 7}\file{i}.bin", 1000 + i);
        }

        var bytes = Bytes(Header(@"C:\"), await TestScan.RootOf(drive));

        foreach (var length in new[] { 3, 8, bytes.Length / 2, bytes.Length * 3 / 4 })
        {
            Assert.Throws<InvalidDataException>(() => Read(bytes[..length]));
        }
    }

    /// <summary>C:\ → d0 → d1 → … , <paramref name="depth"/> folders deep, built directly (no walker).</summary>
    private static ScanNode Chain(int depth)
    {
        var root = new ScanNode(@"C:\", null, NodeKind.Folder, FileAttributes.Directory, DateTime.MinValue);
        var node = root;
        for (var i = 0; i < depth; i++)
        {
            var child = new ScanNode($"d{i}", node, NodeKind.Folder, FileAttributes.Directory, DateTime.MinValue);
            node.PublishChildren([child]);
            node = child;
        }

        return root;
    }

    /// <summary>Compares two trees node by node, without recursion.</summary>
    internal static void AssertSameTree(ScanNode expected, ScanNode actual)
    {
        Assert.Null(actual.Parent);
        var pending = new Stack<(ScanNode Expected, ScanNode Actual)>();
        pending.Push((expected, actual));
        while (pending.TryPop(out var pair))
        {
            var (e, a) = pair;
            Assert.Equal(e.Name, a.Name);
            Assert.Equal(e.Kind, a.Kind);
            Assert.Equal(e.Attributes, a.Attributes);
            Assert.Equal(e.LastWriteUtc, a.LastWriteUtc);
            Assert.Equal(e.LastAccessUtc, a.LastAccessUtc);
            Assert.Equal(e.SizeOnDisk, a.SizeOnDisk);
            Assert.Equal(e.LogicalSize, a.LogicalSize);
            Assert.Equal(e.FileCount, a.FileCount);
            Assert.Equal(e.FolderCount, a.FolderCount);
            Assert.Equal(e.CouldNotRead, a.CouldNotRead);
            Assert.Equal(e.NotScanned, a.NotScanned);
            Assert.Equal(e.Children.Count, a.Children.Count);
            for (var i = 0; i < e.Children.Count; i++)
            {
                Assert.Same(a, a.Children[i].Parent);
                pending.Push((e.Children[i], a.Children[i]));
            }
        }
    }
}
