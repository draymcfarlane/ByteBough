using ByteBough.Core.Cleanup;
using ByteBough.Core.Labels;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Cleanup;

public class TreeUpdateTests
{
    private const long MB = 1_048_576;

    private static Task<Core.Scanning.ScanNode> ScanAsync() => TestScan.RootOf(new FakeDrive()
        .File(@"Users\you\Downloads\old-project\a.zip", 5 * MB, logicalSize: 5 * MB - 10)
        .File(@"Users\you\Downloads\old-project\notes\b.txt", MB, logicalSize: 100)
        .File(@"Users\you\Downloads\c.pdf", 2 * MB)
        .File(@"Windows\notepad.exe", 3 * MB));

    [Fact]
    public async Task Removing_a_node_updates_every_ancestor()
    {
        var root = await ScanAsync();
        var downloads = TestScan.Find(root, @"Users\you\Downloads");
        var you = TestScan.Find(root, @"Users\you");
        var oldProject = TestScan.Find(root, @"Users\you\Downloads\old-project");
        var (size, logical, files, folders) = (root.SizeOnDisk, root.LogicalSize, root.FileCount, root.FolderCount);

        Assert.True(TreeUpdate.Remove(oldProject));

        Assert.DoesNotContain(oldProject, downloads.Children);
        Assert.Equal(["c.pdf"], downloads.Children.Select(c => c.Name));
        Assert.Equal(2 * MB, downloads.SizeOnDisk);
        Assert.Equal(1, downloads.FileCount);
        Assert.Equal(0, downloads.FolderCount);
        Assert.Equal(2 * MB, you.SizeOnDisk);
        Assert.Equal(size - (6 * MB), root.SizeOnDisk);
        Assert.Equal(logical - (5 * MB - 10) - 100, root.LogicalSize);
        Assert.Equal(files - 2, root.FileCount);
        Assert.Equal(folders - 2, root.FolderCount); // old-project and notes
    }

    [Fact]
    public async Task Removing_a_file_updates_every_ancestor()
    {
        var root = await ScanAsync();
        var downloads = TestScan.Find(root, @"Users\you\Downloads");
        var (size, files, folders) = (root.SizeOnDisk, root.FileCount, root.FolderCount);

        Assert.True(TreeUpdate.Remove(TestScan.Find(root, @"Users\you\Downloads\c.pdf")));

        Assert.Equal(["old-project"], downloads.Children.Select(c => c.Name));
        Assert.Equal(6 * MB, downloads.SizeOnDisk);
        Assert.Equal(size - (2 * MB), root.SizeOnDisk);
        Assert.Equal(files - 1, root.FileCount);
        Assert.Equal(folders, root.FolderCount);
    }

    [Fact]
    public async Task Removing_the_root_or_a_node_twice_changes_nothing()
    {
        var root = await ScanAsync();
        var pdf = TestScan.Find(root, @"Users\you\Downloads\c.pdf");
        Assert.True(TreeUpdate.Remove(pdf));
        var size = root.SizeOnDisk;

        Assert.False(TreeUpdate.Remove(pdf));
        Assert.False(TreeUpdate.Remove(root));
        Assert.Equal(size, root.SizeOnDisk);
    }

    [Fact]
    public async Task Find_returns_the_node_at_a_path()
    {
        var root = await ScanAsync();
        var downloads = TestScan.Find(root, @"Users\you\Downloads");

        Assert.Same(downloads, TreeUpdate.Find(root, WinPath.Combine(root.FullPath, @"Users\you\Downloads")));
        Assert.Same(downloads, TreeUpdate.Find(root, WinPath.Combine(root.FullPath, @"users\YOU\downloads\")));
        Assert.Same(root, TreeUpdate.Find(root, root.FullPath));
        Assert.Null(TreeUpdate.Find(root, WinPath.Combine(root.FullPath, @"Users\nobody")));
        Assert.Null(TreeUpdate.Find(root, @"Z:\Users\you"));
    }

    [Fact]
    public async Task Moving_a_node_into_another_folder_keeps_the_totals()
    {
        var root = await ScanAsync();
        var oldProject = TestScan.Find(root, @"Users\you\Downloads\old-project");
        var downloads = TestScan.Find(root, @"Users\you\Downloads");
        var windows = TestScan.Find(root, "Windows");
        var (size, logical, files, folders) = (root.SizeOnDisk, root.LogicalSize, root.FileCount, root.FolderCount);

        var moved = TreeUpdate.MoveInto(oldProject, windows, "old-project (2)", new StubLabeler());

        Assert.NotNull(moved);
        Assert.Equal(WinPath.Combine(root.FullPath, @"Windows\old-project (2)"), moved.FullPath);
        Assert.Equal(["notepad.exe", "old-project (2)"], windows.Children.Select(c => c.Name).Order());
        Assert.Equal(["c.pdf"], downloads.Children.Select(c => c.Name));
        Assert.Equal(2 * MB, downloads.SizeOnDisk);
        Assert.Equal(9 * MB, windows.SizeOnDisk);
        Assert.Equal(3, windows.FileCount);
        Assert.Equal(2, windows.FolderCount); // old-project (2) and notes
        Assert.Equal((size, logical, files, folders), (root.SizeOnDisk, root.LogicalSize, root.FileCount, root.FolderCount));
        Assert.Equal((6 * MB, 5 * MB - 10 + 100, 2L, 1L), (moved.SizeOnDisk, moved.LogicalSize, moved.FileCount, moved.FolderCount));
        Assert.Equal(oldProject.Label, moved.Label);
        var b = TestScan.Find(root, @"Windows\old-project (2)\notes\b.txt");
        Assert.Equal((MB, 100L), (b.SizeOnDisk, b.LogicalSize));
    }

    [Fact]
    public async Task Moving_into_itself_a_file_or_from_outside_the_tree_changes_nothing()
    {
        var root = await ScanAsync();
        var oldProject = TestScan.Find(root, @"Users\you\Downloads\old-project");
        var notes = TestScan.Find(root, @"Users\you\Downloads\old-project\notes");
        var pdf = TestScan.Find(root, @"Users\you\Downloads\c.pdf");
        var windows = TestScan.Find(root, "Windows");
        TreeUpdate.Remove(pdf);
        var (size, files, folders) = (root.SizeOnDisk, root.FileCount, root.FolderCount);

        Assert.Null(TreeUpdate.MoveInto(oldProject, notes, "old-project", new StubLabeler()));
        Assert.Null(TreeUpdate.MoveInto(oldProject, oldProject, "old-project", new StubLabeler()));
        Assert.Null(TreeUpdate.MoveInto(oldProject, TestScan.Find(root, @"Windows\notepad.exe"), "old-project", new StubLabeler()));
        Assert.Null(TreeUpdate.MoveInto(pdf, windows, "c.pdf", new StubLabeler()));
        Assert.Null(TreeUpdate.MoveInto(root, windows, "root", new StubLabeler()));

        Assert.Same(oldProject, TestScan.Find(root, @"Users\you\Downloads\old-project"));
        Assert.Equal((size, files, folders), (root.SizeOnDisk, root.FileCount, root.FolderCount));
        Assert.Equal(["notepad.exe"], windows.Children.Select(c => c.Name));
    }

    // Task 10: a cache moved into a folder of yours isn't a cache there any more.
    [Fact]
    public async Task A_moved_cache_is_relabeled_at_its_new_place()
    {
        var labeler = new CacheUnderAppData();
        var root = await TestScan.RootOf(new FakeDrive()
            .File(@"Users\you\AppData\Local\npm-cache\x.bin", MB)
            .File(@"Users\you\Archive\keep.txt", MB), labeler);
        var cache = TestScan.Find(root, @"Users\you\AppData\Local\npm-cache");
        Assert.Equal(LabelKind.Cache, cache.Label.Kind);

        var moved = TreeUpdate.MoveInto(cache, TestScan.Find(root, @"Users\you\Archive"), "npm-cache", labeler);

        Assert.NotNull(moved);
        Assert.Equal(LabelKind.YourFiles, moved.Label.Kind);
        Assert.Equal(LabelKind.YourFiles, TestScan.Find(root, @"Users\you\Archive\npm-cache\x.bin").Label.Kind);
    }

    private sealed class CacheUnderAppData : ILabeler
    {
        private static readonly Label Cache = new(LabelKind.Cache, "Cache", "test", Selectable: true);

        public Label LabelFor(ScanNode node) =>
            node.FullPath.Contains(@"\AppData\", StringComparison.OrdinalIgnoreCase) ? Cache : StubLabeler.Yours;
    }
}
