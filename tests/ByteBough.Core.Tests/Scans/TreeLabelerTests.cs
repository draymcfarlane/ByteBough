using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Scans;

public class TreeLabelerTests
{
    private static async Task<ScanNode> LoadedTree(long? expectedBytes = null)
    {
        var drive = new FakeDrive()
            .File(@"Windows\System32\kernel.dll", 8192)
            .File(@"Users\you\a.txt", 4096);
        var scanned = await TestScan.RootOf(drive, new StubLabeler(@"C:\Windows"), expectedBytes);

        using var stream = new MemoryStream();
        ScanResultFile.Write(stream, new ScanResultHeader(ScanResultFile.CurrentVersion, @"C:\", DateTime.UtcNow, expectedBytes, ScanOutcome.Completed), scanned);
        stream.Position = 0;
        return ScanResultFile.Read(stream).Root;
    }

    [Fact]
    public async Task Relabels_a_loaded_tree_and_sets_ContainsSystem()
    {
        var root = await LoadedTree(expectedBytes: 1_000_000);
        Assert.False(root.ContainsSystem);

        TreeLabeler.Apply(root, new StubLabeler(@"C:\Windows"));

        Assert.Same(StubLabeler.Sys, TestScan.Find(root, @"Windows\System32\kernel.dll").Label);
        Assert.Same(StubLabeler.Yours, TestScan.Find(root, @"Users\you\a.txt").Label);
        Assert.True(root.ContainsSystem);
        Assert.False(TestScan.Find(root, "Users").ContainsSystem);

        var unreadable = Assert.Single(root.Children, c => c.Kind == NodeKind.UnreadableSpace);
        Assert.Equal(LabelKind.System, unreadable.Label.Kind);
        Assert.False(unreadable.Label.Selectable);
    }

    [Fact]
    public async Task Labels_each_parent_before_its_children()
    {
        var root = await LoadedTree();
        var labeler = new ParentFirstCheck();

        TreeLabeler.Apply(root, labeler);

        Assert.Equal(0, labeler.Violations);
        Assert.Equal(7, labeler.Calls); // C:\, Windows, System32, kernel.dll, Users, you, a.txt: each once
    }

    [Fact]
    public async Task Labeling_again_recomputes_ContainsSystem()
    {
        var root = await LoadedTree();
        TreeLabeler.Apply(root, new StubLabeler(@"C:\Windows"));
        Assert.True(root.ContainsSystem);

        TreeLabeler.Apply(root, new StubLabeler());

        Assert.False(root.ContainsSystem);
        Assert.False(TestScan.Find(root, "Windows").ContainsSystem);
    }

    private sealed class ParentFirstCheck : ILabeler
    {
        public int Calls { get; private set; }

        public int Violations { get; private set; }

        public Label LabelFor(ScanNode node)
        {
            Calls++;
            if (node.Parent is { } parent && ReferenceEquals(parent.Label, Label.Pending))
            {
                Violations++;
            }

            return StubLabeler.Yours;
        }
    }
}
