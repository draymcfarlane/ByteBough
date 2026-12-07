using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Windows.Scanning;

namespace ByteBough.Windows.Tests.Scanning;

public class StandardScannerTests
{
    private const int MB = 1024 * 1024;

    [Fact]
    public async Task Hard_links_share_a_file_id_and_scanner_counts_once()
    {
        using var temp = new TempFolder();
        temp.File(@"a\big.bin", 1 * MB);
        temp.HardLink(@"b\big.bin", @"a\big.bin");

        var a = new Win32DirectoryReader().Read(temp.PathOf("a")).Entries.Single();
        var b = new Win32DirectoryReader().Read(temp.PathOf("b")).Entries.Single();
        Assert.Equal(a.FileId, b.FileId);

        var session = await ScanAsync(temp.Root);

        Assert.Equal(a.AllocatedSize, session.Root.SizeOnDisk);
        Assert.Equal(2, session.Root.FileCount);
    }

    [Fact]
    public async Task Junction_is_a_reparse_point_and_is_not_followed()
    {
        using var temp = new TempFolder();
        temp.File(@"real\data.bin", 1 * MB);
        temp.Junction("link", "real");

        var link = new Win32DirectoryReader().Read(temp.Root).Entries.Single(e => e.Name == "link");
        Assert.True(link.IsFolder);
        Assert.True(link.Attributes.HasFlag(FileAttributes.ReparsePoint));
        Assert.Equal(0xA0000003u, link.ReparseTag); // IO_REPARSE_TAG_MOUNT_POINT

        var session = await ScanAsync(temp.Root);

        var linkNode = session.Root.Children.Single(c => c.Name == "link");
        Assert.Empty(linkNode.Children);
        Assert.Equal(session.Root.Children.Single(c => c.Name == "real").SizeOnDisk, session.Root.SizeOnDisk);
        Assert.Equal(ScanOutcome.Completed, await session.Completion);
    }

    [Fact]
    public async Task Scans_a_temp_tree_and_totals_match()
    {
        using var temp = new TempFolder();
        temp.File(@"x\one.bin", 64 * 1024);
        temp.File(@"x\y\two.bin", 128 * 1024);
        temp.File("three.txt", 3);

        var session = await ScanAsync(temp.Root);

        Assert.Equal(3, session.Root.FileCount);
        Assert.Equal(2, session.Root.FolderCount);
        Assert.Equal(64 * 1024 + 128 * 1024 + 3, session.Root.LogicalSize);
        Assert.Equal(0, session.GetProgress().UnreadableFolders);
    }

    private static async Task<ScanSession> ScanAsync(string root)
    {
        var session = new StandardScanner().Start(new ScanRequest(root, ExpectedBytes: null, MaxParallelism: 2),
            new YoursLabeler(), CancellationToken.None);
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        return session;
    }

    private sealed class YoursLabeler : ILabeler
    {
        private static readonly Label Yours = new(LabelKind.YourFiles, "Your files", "test", Selectable: true);

        public Label LabelFor(ScanNode node) => Yours;
    }
}
