using ByteBough.Core.Cleanup;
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
}
