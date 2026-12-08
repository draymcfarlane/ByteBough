using ByteBough.Core.Scanning;
using ByteBough.Core.Suggestions;
using ByteBough.Core.Tests.Fakes;
using static ByteBough.Core.Tests.Fakes.FakeContents;

namespace ByteBough.Core.Tests.Suggestions;

public class DuplicateFinderTests
{
    private const long MB = 1_048_576;
    private const FileAttributes RecallOnOpen = (FileAttributes)0x40000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    private static readonly DateTime Older = new(2024, 3, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Newer = new(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc);

    private readonly FakeDrive _drive = new();
    private readonly FakeContents _contents = new();

    [Fact]
    public async Task Identical_files_are_grouped_and_one_is_kept()
    {
        var report = Bytes(2 * MB, 1);
        Add(@"Users\you\Documents\report.pdf", report);
        Add(@"Users\you\Documents\Old\report.pdf", report);
        Add(@"Users\you\Documents\other.pdf", Bytes(2 * MB, 2));

        var group = Assert.Single(await FindAsync());

        Assert.Equal(2 * MB, group.SizeEach);
        Assert.Equal(@"C:\Users\you\Documents\report.pdf", group.Keep.FullPath);
        Assert.Equal([@"C:\Users\you\Documents\Old\report.pdf"], group.Remove.Select(n => n.FullPath));
    }

    [Fact]
    public async Task Same_size_files_differing_in_the_middle_are_not_duplicates()
    {
        var a = Bytes(3 * MB, 3);
        var b = (byte[])a.Clone();
        b[(int)(1.5 * MB)] ^= 0x01;
        Add(@"Users\you\Documents\a.bin", a);
        Add(@"Users\you\Documents\b.bin", b);

        Assert.Empty(await FindAsync());

        // Their first and last 64 KB match, so both were read in full before being told apart.
        Assert.Equal(4, _contents.Opened.Count);
    }

    [Fact]
    public async Task Files_under_1_MB_are_ignored()
    {
        var small = Bytes(MB - 1, 4);
        var exact = Bytes(MB, 5);
        Add(@"Users\you\Documents\small1.bin", small);
        Add(@"Users\you\Documents\small2.bin", small);
        Add(@"Users\you\Documents\exact1.bin", exact);
        Add(@"Users\you\Documents\exact2.bin", exact);

        var group = Assert.Single(await FindAsync());

        Assert.Equal(MB, group.SizeEach);
        Assert.DoesNotContain(_contents.Opened, path => path.Contains("small", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Online_only_files_are_never_opened()
    {
        var clip = Bytes(2 * MB, 6);
        Add(@"Users\you\Videos\clip.mp4", clip);
        Add(@"Users\you\OneDrive\clip.mp4", clip, attributes: FileAttributes.Archive | RecallOnDataAccess);
        Add(@"Users\you\OneDrive\clip-2.mp4", clip, attributes: RecallOnOpen);
        Add(@"Users\you\OneDrive\clip-3.mp4", clip, attributes: FileAttributes.Offline);
        _contents.OnlineOnly(@"C:\Users\you\OneDrive\clip.mp4")
            .OnlineOnly(@"C:\Users\you\OneDrive\clip-2.mp4")
            .OnlineOnly(@"C:\Users\you\OneDrive\clip-3.mp4");

        Assert.Empty(await FindAsync());
    }

    [Fact]
    public async Task Second_hard_link_is_not_a_duplicate()
    {
        var big = Bytes(2 * MB, 7);
        Add(@"Users\you\Documents\big.bin", big);
        _drive.HardLink(@"Users\you\Documents\link.bin", sameAs: @"Users\you\Documents\big.bin");
        _contents.Add(@"C:\Users\you\Documents\link.bin", big);

        Assert.Empty(await FindAsync());
    }

    [Fact]
    public async Task Copy_outside_Downloads_is_kept()
    {
        var photo = Bytes(4 * MB, 8);
        Add(@"Users\you\Downloads\IMG_2041.jpg", photo, lastWriteUtc: Older);
        Add(@"Users\you\Downloads\IMG_2041 (1).jpg", photo, lastWriteUtc: Older);
        Add(@"Users\you\Pictures\2026\IMG_2041.jpg", photo, lastWriteUtc: Newer);

        var group = Assert.Single(await FindAsync());

        Assert.Equal(@"C:\Users\you\Pictures\2026\IMG_2041.jpg", group.Keep.FullPath);
        Assert.Equal(
            [@"C:\Users\you\Downloads\IMG_2041 (1).jpg", @"C:\Users\you\Downloads\IMG_2041.jpg"],
            group.Remove.Select(n => n.FullPath).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Copy_without_a_copy_marker_is_kept()
    {
        var iso = Bytes(5 * MB, 9);
        Add(@"Users\you\Desktop\ubuntu-24.04 (1).iso", iso, lastWriteUtc: Older);
        Add(@"Users\you\Downloads\ubuntu-24.04.iso", iso, lastWriteUtc: Newer);

        var group = Assert.Single(await FindAsync());

        Assert.Equal(@"C:\Users\you\Downloads\ubuntu-24.04.iso", group.Keep.FullPath);
    }

    [Theory]
    [InlineData("report - Copy.pdf")]
    [InlineData("report - Copy (2).pdf")]
    [InlineData("Copy of report.pdf")]
    [InlineData("report (3).pdf")]
    public async Task Copy_markers_are_recognized(string copyName)
    {
        var pdf = Bytes(2 * MB, 10);
        Add(@"Users\you\Documents\" + copyName, pdf, lastWriteUtc: Older);
        Add(@"Users\you\Documents\Work\report.pdf", pdf, lastWriteUtc: Newer);

        var group = Assert.Single(await FindAsync());

        Assert.Equal(@"C:\Users\you\Documents\Work\report.pdf", group.Keep.FullPath);
    }

    [Fact]
    public async Task Oldest_copy_is_kept_when_names_are_alike()
    {
        var song = Bytes(2 * MB, 11);
        Add(@"Users\you\Music\Albums\2019\song.mp3", song, lastWriteUtc: Older);
        Add(@"Users\you\Music\song.mp3", song, lastWriteUtc: Newer);

        var group = Assert.Single(await FindAsync());

        Assert.Equal(@"C:\Users\you\Music\Albums\2019\song.mp3", group.Keep.FullPath);
    }

    [Fact]
    public async Task Only_your_files_are_considered()
    {
        var dll = Bytes(2 * MB, 12);
        Add(@"Windows\System32\a.dll", dll);
        Add(@"Windows\SysWOW64\a.dll", dll);

        Assert.Empty(await FindAsync(new StubLabeler(@"C:\Windows")));
        Assert.Empty(_contents.Opened);
    }

    [Fact]
    public async Task Unreadable_file_drops_out_of_its_group()
    {
        var data = Bytes(2 * MB, 13);
        Add(@"Users\you\Documents\a.bin", data);
        Add(@"Users\you\Documents\b.bin", data);
        Add(@"Users\you\Documents\c.bin", data);
        var pair = Bytes(3 * MB, 14);
        Add(@"Users\you\Music\x.bin", pair);
        Add(@"Users\you\Music\y.bin", pair);
        _contents.Unreadable(@"C:\Users\you\Documents\b.bin").Unreadable(@"C:\Users\you\Music\y.bin");

        var group = Assert.Single(await FindAsync());

        Assert.Equal(@"C:\Users\you\Documents\a.bin", group.Keep.FullPath);
        Assert.Equal([@"C:\Users\you\Documents\c.bin"], group.Remove.Select(n => n.FullPath));
    }

    [Fact]
    public async Task Groups_saving_the_most_come_first()
    {
        AddCopies("small", Bytes(2 * MB, 15), copies: 2);                // saves 2 MB
        AddCopies("triple", Bytes(MB + (MB / 2), 16), copies: 3);        // saves 3 MB
        AddCopies("large", Bytes(5 * MB, 17), copies: 2);                // saves 5 MB

        var groups = await FindAsync();

        Assert.Equal(["large", "triple", "small"], groups.Select(g => g.Keep.Parent!.Name));
    }

    [Fact]
    public async Task Progress_reaches_the_total()
    {
        AddCopies("one", Bytes(2 * MB, 18), copies: 2);
        Add(@"Users\you\Documents\lonely.bin", Bytes(2 * MB, 19));
        Add(@"Users\you\Documents\same-size.bin", Bytes(2 * MB, 20));
        var progress = new ListProgress<DuplicateProgress>();

        await FindAsync(progress: progress);

        var last = progress.Reports[^1];
        Assert.True(last.BytesToHash > 0);
        Assert.Equal(last.BytesToHash, last.BytesHashed);
        Assert.Equal(progress.Reports.Select(p => p.BytesHashed).Order(), progress.Reports.Select(p => p.BytesHashed));
    }

    [Fact]
    public async Task Cancel_stops_hashing()
    {
        for (var i = 0; i < 10; i++)
        {
            AddCopies("pair" + i, Bytes(2 * MB, 100 + i), copies: 2);
        }

        var root = await TestScan.RootOf(_drive);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var finder = new DuplicateFinder(_contents, TestFolders.You);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => finder.FindAsync(root, new CancelOnReport(cts), cts.Token));

        // 20 files would mean 40 opens (a first look, then a full read); it stopped straight away.
        Assert.InRange(_contents.Opened.Count, 1, 3);
    }

    private void Add(string path, byte[] bytes, DateTime? lastWriteUtc = null, FileAttributes attributes = FileAttributes.Normal)
    {
        _drive.File(path, bytes.Length, lastWriteUtc: lastWriteUtc, attributes: attributes);
        _contents.Add(@"C:\" + path, bytes);
    }

    private void AddCopies(string folder, byte[] bytes, int copies)
    {
        for (var i = 0; i < copies; i++)
        {
            Add($@"Users\you\Documents\{folder}\{new string('c', i + 1)}.bin", bytes);
        }
    }

    private async Task<IReadOnlyList<DuplicateGroup>> FindAsync(ILabeler? labeler = null, IProgress<DuplicateProgress>? progress = null)
    {
        var root = await TestScan.RootOf(_drive, labeler);
        return await new DuplicateFinder(_contents, TestFolders.You).FindAsync(root, progress, TestContext.Current.CancellationToken);
    }

    private sealed class CancelOnReport(CancellationTokenSource cts) : IProgress<DuplicateProgress>
    {
        public void Report(DuplicateProgress value) => cts.Cancel();
    }
}
