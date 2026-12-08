using ByteBough.Core.Scanning;
using ByteBough.Core.Suggestions;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Suggestions;

public class SuggestionTicksTests
{
    private const long MB = 1_048_576;

    private readonly SuggestionTicks _ticks = new();
    private ScanNode _folder = null!;
    private ScanNode _inFolder = null!;
    private ScanNode _shared = null!;

    [Fact]
    public async Task Ticking_two_items_that_share_a_file_counts_it_once()
    {
        await ScanAsync();
        var first = Item(_inFolder, _shared);
        var second = Item(_shared);

        _ticks.Tick(first);
        _ticks.Tick(second);

        Assert.Equal(2, _ticks.Count);
        Assert.Equal(5 * MB, _ticks.TotalSize);
        Assert.Equal([_inFolder, _shared], _ticks.Nodes);
    }

    [Fact]
    public async Task Ticking_a_folder_and_a_file_inside_it_counts_the_file_once()
    {
        await ScanAsync();

        _ticks.Tick(Item(_inFolder));
        _ticks.Tick(Item(_folder));

        Assert.Equal(3 * MB, _ticks.TotalSize);
        Assert.Equal([_folder], _ticks.Nodes);
    }

    [Fact]
    public async Task Unticking_one_of_them_keeps_the_shared_file_ticked()
    {
        await ScanAsync();
        var first = Item(_inFolder, _shared);
        var second = Item(_shared);
        _ticks.Tick(first);
        _ticks.Tick(second);

        _ticks.Untick(second);

        Assert.True(_ticks.IsTicked(first));
        Assert.False(_ticks.IsTicked(second));
        Assert.Equal(1, _ticks.Count);
        Assert.Equal(5 * MB, _ticks.TotalSize);

        _ticks.Untick(first);

        Assert.Equal(0, _ticks.Count);
        Assert.Equal(0, _ticks.TotalSize);
        Assert.Empty(_ticks.Nodes);
    }

    [Fact]
    public async Task Ticking_the_same_item_twice_counts_it_once()
    {
        await ScanAsync();
        var item = Item(_shared);

        _ticks.Tick(item);
        _ticks.Tick(item);

        Assert.Equal(1, _ticks.Count);
        Assert.Equal(4 * MB, _ticks.TotalSize);
    }

    [Fact]
    public async Task Items_with_the_same_words_are_still_different_items()
    {
        await ScanAsync();
        var first = Item(_shared);
        var lookalike = Item(_shared);

        _ticks.Tick(first);

        Assert.False(_ticks.IsTicked(lookalike));
    }

    private async Task ScanAsync()
    {
        var drive = new FakeDrive()
            .File(@"Folder\a.bin", MB)
            .File(@"Folder\b.bin", 2 * MB)
            .File(@"shared.bin", 4 * MB);
        var root = await TestScan.RootOf(drive);
        _folder = TestScan.Find(root, "Folder");
        _inFolder = TestScan.Find(root, @"Folder\a.bin");
        _shared = TestScan.Find(root, "shared.bin");
    }

    private static SuggestionItem Item(params ScanNode[] nodes) =>
        new("item", "detail", nodes, nodes.Sum(n => n.SizeOnDisk));
}
