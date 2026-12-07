using ByteBough.Core.Explorer;
using ByteBough.Core.Scanning;
using ByteBough.Core.Tests.Fakes;
using static ByteBough.Core.Tests.Fakes.TestScan;

namespace ByteBough.Core.Tests.Explorer;

public class TreeRowsTests
{
    private const long KB = 1024;

    // C:\ { big\ { x 5, y 2, sub\ { z 1 } }, mid.bin 3, a.bin 1 }  (sizes in KB)
    private static Task<ScanNode> SampleAsync() => RootOf(new FakeDrive()
        .File("a.bin", 1 * KB)
        .File(@"big\x.bin", 5 * KB).File(@"big\y.bin", 2 * KB).File(@"big\sub\z.bin", 1 * KB)
        .File("mid.bin", 3 * KB));

    [Fact]
    public async Task Starts_with_root_expanded_and_children_largest_first()
    {
        var root = await SampleAsync();

        var tree = new TreeRows(root);

        Assert.Equal(["C:\\", "big", "mid.bin", "a.bin"], tree.Rows.Select(r => r.Node!.Name));
        Assert.Equal([0, 1, 1, 1], tree.Rows.Select(r => r.Depth));
        Assert.True(tree.Rows[0].IsExpanded);
        Assert.False(tree.Rows[1].IsExpanded);
    }

    [Fact]
    public async Task Expand_inserts_children_after_the_row_one_level_deeper()
    {
        var tree = new TreeRows(await SampleAsync());

        var change = tree.Toggle(1); // big

        Assert.Equal(new RowChange(2, 0, 3), change);
        Assert.True(tree.Rows[1].IsExpanded);
        Assert.Equal(["C:\\", "big", "x.bin", "y.bin", "sub", "mid.bin", "a.bin"], tree.Rows.Select(r => r.Node!.Name));
        Assert.Equal([0, 1, 2, 2, 2, 1, 1], tree.Rows.Select(r => r.Depth));
    }

    [Fact]
    public async Task Collapse_removes_all_descendant_rows()
    {
        var tree = new TreeRows(await SampleAsync());
        tree.Toggle(1);                 // big
        tree.Toggle(tree.IndexOf(Find(tree.Rows[0].Node!, @"big\sub"))); // big\sub, one level further down

        var change = tree.Toggle(1);    // collapse big

        Assert.Equal(new RowChange(2, 4, 0), change);
        Assert.False(tree.Rows[1].IsExpanded);
        Assert.Equal(["C:\\", "big", "mid.bin", "a.bin"], tree.Rows.Select(r => r.Node!.Name));
    }

    [Fact]
    public async Task Toggling_a_file_does_nothing()
    {
        var tree = new TreeRows(await SampleAsync());

        var change = tree.Toggle(2); // mid.bin

        Assert.Equal(0, change.Removed);
        Assert.Equal(0, change.Inserted);
        Assert.Equal(4, tree.Rows.Count);
        Assert.False(tree.Rows[2].IsExpanded);
    }

    [Fact]
    public async Task Folder_with_1000_children_shows_500_plus_summary_row()
    {
        var drive = new FakeDrive();
        for (int i = 1; i <= 1000; i++)
        {
            drive.File($@"many\f{i:0000}.bin", i * KB);
        }

        var tree = new TreeRows(await RootOf(drive));

        var change = tree.Toggle(1); // many

        Assert.Equal(501, change.Inserted);
        Assert.Equal("f1000.bin", tree.Rows[2].Node!.Name); // largest first
        var summary = tree.Rows[^1];
        Assert.Null(summary.Node);
        Assert.Equal(2, summary.Depth);
        Assert.Equal(500, summary.HiddenCount);
        Assert.Equal(Enumerable.Range(1, 500).Sum(i => i * KB), summary.HiddenSize);
    }

    [Fact]
    public async Task Toggling_the_summary_row_does_nothing()
    {
        var drive = new FakeDrive();
        for (int i = 1; i <= 5; i++)
        {
            drive.File($"f{i}.bin", i * KB);
        }

        var tree = new TreeRows(await RootOf(drive), maxChildRows: 3);

        var change = tree.Toggle(tree.Rows.Count - 1);

        Assert.Equal(0, change.Inserted + change.Removed);
        Assert.Equal(5, tree.Rows.Count); // root, 3 files, "+ 2 smaller items"
    }

    [Fact]
    public async Task Reveal_expands_every_ancestor()
    {
        var root = await SampleAsync();
        var tree = new TreeRows(root);
        var z = Find(root, @"big\sub\z.bin");

        var change = tree.Reveal(z);

        int index = tree.IndexOf(z);
        Assert.True(index > 0);
        Assert.Equal(3, tree.Rows[index].Depth);
        Assert.True(tree.Rows[tree.IndexOf(Find(root, "big"))].IsExpanded);
        Assert.True(tree.Rows[tree.IndexOf(Find(root, @"big\sub"))].IsExpanded);
        Assert.Equal(new RowChange(2, 0, 4), change); // big's 3 children, then sub's 1
    }

    [Fact]
    public async Task Reveal_of_a_visible_row_changes_nothing()
    {
        var root = await SampleAsync();
        var tree = new TreeRows(root);

        var change = tree.Reveal(Find(root, "mid.bin"));

        Assert.Equal(0, change.Inserted + change.Removed);
        Assert.Equal(2, tree.IndexOf(Find(root, "mid.bin")));
    }

    [Fact]
    public async Task IndexOf_a_hidden_node_is_minus_one()
    {
        var root = await SampleAsync();

        Assert.Equal(-1, new TreeRows(root).IndexOf(Find(root, @"big\x.bin")));
    }
}
