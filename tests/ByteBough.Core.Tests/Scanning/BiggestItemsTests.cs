using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Scanning;

public class BiggestItemsTests
{
    private const long GB = 1024L * 1024 * 1024;

    [Fact]
    public async Task Skips_past_folders_where_one_child_holds_most_of_the_size()
    {
        // C:\{Users\you{Downloads 71, AppData 22, Documents 14}, Windows 38}. No single file dominates its folder.
        var drive = new FakeDrive()
            .File(@"Users\you\Downloads\a.bin", 25 * GB).File(@"Users\you\Downloads\b.bin", 25 * GB).File(@"Users\you\Downloads\c.bin", 21 * GB)
            .File(@"Users\you\AppData\a.bin", 8 * GB).File(@"Users\you\AppData\b.bin", 7 * GB).File(@"Users\you\AppData\c.bin", 7 * GB)
            .File(@"Users\you\Documents\a.bin", 5 * GB).File(@"Users\you\Documents\b.bin", 5 * GB).File(@"Users\you\Documents\c.bin", 4 * GB)
            .File(@"Windows\a.bin", 13 * GB).File(@"Windows\b.bin", 13 * GB).File(@"Windows\c.bin", 12 * GB);
        var root = await ScanAsync(drive);

        var biggest = BiggestItems.Find(root, count: 3);

        Assert.Equal([@"C:\Users\you\Downloads", @"C:\Windows", @"C:\Users\you\AppData"], biggest.Select(n => n.FullPath));
    }

    [Fact]
    public async Task Never_lists_a_folder_with_its_own_child()
    {
        var drive = new FakeDrive()
            .File(@"a\big\x.bin", 40 * GB).File(@"a\big\y.bin", 40 * GB).File(@"a\small.bin", 20 * GB)
            .File("z.bin", 10 * GB);
        var root = await ScanAsync(drive);

        var biggest = BiggestItems.Find(root, count: 5);

        Assert.Contains(biggest, n => n.FullPath == @"C:\a\big");
        Assert.DoesNotContain(biggest, n => n.FullPath == @"C:\a");
        foreach (var item in biggest)
        {
            Assert.DoesNotContain(biggest, other => other != item && WinPath.IsSameOrUnder(other.FullPath, item.FullPath));
        }
    }

    [Fact]
    public async Task Fewer_items_than_count_returns_all()
    {
        var drive = new FakeDrive().File("one.bin", 1 * GB).File("two.bin", 2 * GB);
        var root = await ScanAsync(drive);

        var biggest = BiggestItems.Find(root);

        Assert.Equal(["two.bin", "one.bin"], biggest.Select(n => n.Name));
    }

    [Fact]
    public async Task Excludes_space_it_could_not_read()
    {
        var drive = new FakeDrive().File(@"a\one.bin", 1 * GB).File("two.bin", 2 * GB);
        var root = await ScanAsync(drive, expectedBytes: 100 * GB);
        Assert.Contains(root.Children, c => c.Kind == NodeKind.UnreadableSpace); // the setup worked

        var biggest = BiggestItems.Find(root);

        Assert.DoesNotContain(biggest, n => n.Kind == NodeKind.UnreadableSpace);
        Assert.Equal(2, biggest.Count);
    }

    private static async Task<ScanNode> ScanAsync(FakeDrive drive, long? expectedBytes = null)
    {
        var session = new DirectoryWalker(drive, new StubLabeler())
            .Start(new ScanRequest(drive.Root, expectedBytes, 4), CancellationToken.None);
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        return session.Root;
    }
}
