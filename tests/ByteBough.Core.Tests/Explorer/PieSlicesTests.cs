using ByteBough.Core.Explorer;
using ByteBough.Core.Tests.Fakes;
using static ByteBough.Core.Tests.Fakes.TestScan;

namespace ByteBough.Core.Tests.Explorer;

public class PieSlicesTests
{
    private const long GB = 1024L * 1024 * 1024;

    [Fact]
    public async Task Six_children_give_four_largest_plus_Other()
    {
        var root = await RootOf(new FakeDrive()
            .File(@"you\Downloads\a.bin", 71 * GB).File(@"you\AppData\a.bin", 22 * GB)
            .File(@"you\Documents\a.bin", 14 * GB).File(@"you\Videos\a.bin", 11 * GB)
            .File(@"you\Desktop\a.bin", 5 * GB).File(@"you\Music\a.bin", 3 * GB));
        var you = Find(root, "you");

        var slices = PieSlices.For(you);

        Assert.Equal(["Downloads", "AppData", "Documents", "Videos", "Other"], slices.Select(s => s.Name));
        Assert.Equal([71 * GB, 22 * GB, 14 * GB, 11 * GB, 8 * GB], slices.Select(s => s.Size));
        Assert.Same(Find(root, @"you\Downloads"), slices[0].Node);
        Assert.Null(slices[^1].Node);
    }

    [Fact]
    public async Task Five_or_fewer_children_have_no_Other()
    {
        var root = await RootOf(new FakeDrive()
            .File("a.bin", 5 * GB).File("b.bin", 4 * GB).File("c.bin", 3 * GB).File("d.bin", 2 * GB).File("e.bin", 1 * GB));

        var slices = PieSlices.For(root);

        Assert.Equal(["a.bin", "b.bin", "c.bin", "d.bin", "e.bin"], slices.Select(s => s.Name));
        Assert.All(slices, s => Assert.NotNull(s.Node));
    }

    [Fact]
    public async Task Empty_folder_has_no_slices()
    {
        var root = await RootOf(new FakeDrive().Folder("empty"));

        Assert.Empty(PieSlices.For(Find(root, "empty")));
    }

    [Fact]
    public async Task Zero_size_children_are_left_out()
    {
        var root = await RootOf(new FakeDrive()
            .File("big.bin", 5 * GB).File("nothing.txt", 0).Folder("empty")
            .File("a.bin", 4 * GB).File("b.bin", 3 * GB).File("c.bin", 2 * GB).File("d.bin", 1 * GB));

        var slices = PieSlices.For(root);

        Assert.Equal(["big.bin", "a.bin", "b.bin", "c.bin", "d.bin"], slices.Select(s => s.Name)); // 5 left, so no Other
    }

    [Fact]
    public async Task File_has_no_slices()
    {
        var root = await RootOf(new FakeDrive().File("a.bin", 5 * GB));

        Assert.Empty(PieSlices.For(Find(root, "a.bin")));
    }
}
