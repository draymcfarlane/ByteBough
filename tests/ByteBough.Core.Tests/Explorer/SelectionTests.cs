using ByteBough.Core.Explorer;
using ByteBough.Core.Formatting;
using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Core.Tests.Fakes;
using static ByteBough.Core.Tests.Fakes.TestScan;

namespace ByteBough.Core.Tests.Explorer;

public class SelectionTests
{
    private const long MB = 1024 * 1024;
    private const long GB = 1024 * MB;

    private static Task<ScanNode> SampleAsync(long? expectedBytes = null) => RootOf(new FakeDrive()
            .File(@"Windows\system.dll", 10 * MB)
            .File(@"Users\you\AppData\Local\npm-cache\x.bin", (long)(6.1 * GB))
            .File(@"Users\you\AppData\Local\Temp\y.tmp", (long)(3.2 * GB))
            .File(@"Users\you\Documents\report_v1.docx", 38 * MB)
            .Denied(@"Users\you\Locked"),
        new StubLabeler(@"C:\Windows"),
        expectedBytes);

    [Fact]
    public async Task System_item_cannot_be_selected()
    {
        var root = await SampleAsync();
        var selection = new Selection();

        Assert.False(Selection.CanSelect(Find(root, "Windows")));
        Assert.False(selection.TryAdd(Find(root, "Windows")));
        Assert.Equal(0, selection.Count);
    }

    [Fact]
    public async Task Folder_containing_System_cannot_be_selected()
    {
        var root = await SampleAsync();

        Assert.False(Selection.CanSelect(root)); // C:\ holds Windows
        Assert.False(new Selection().TryAdd(root));
    }

    [Fact]
    public async Task A_never_scan_folder_and_the_folders_above_it_cannot_be_selected()
    {
        var root = await RootOf(new FakeDrive()
                .File(@"Users\you\Videos\film.mkv", 4 * GB)
                .File(@"Users\you\Documents\report.docx", 38 * MB),
            neverScan: [@"C:\Users\you\Videos"]);
        var selection = new Selection();

        Assert.False(Selection.CanSelect(Find(root, @"Users\you\Videos")));
        Assert.False(Selection.CanSelect(Find(root, @"Users\you")));
        Assert.False(Selection.CanSelect(Find(root, "Users")));
        Assert.False(selection.TryAdd(Find(root, @"Users\you")));
        Assert.True(selection.TryAdd(Find(root, @"Users\you\Documents"))); // items beside it can still be picked
        Assert.Equal(1, selection.Count);
    }

    // Windows' own folders can't be ticked as a whole, and neither can a folder holding one: ticking C:\Users
    // would take your user folder with it, and ticking OneDrive would take a Documents folder moved into it.
    [Fact]
    public async Task Folder_holding_a_folder_Windows_uses_cannot_be_selected()
    {
        var folders = TestFolders.You with { Documents = @"C:\Users\you\OneDrive\Documents" };
        var labeler = new LabelEngine(RuleSet.LoadBuiltIn(), folders, []);
        var root = await RootOf(new FakeDrive()
            .File(@"Users\you\OneDrive\Documents\report.docx", MB)
            .File(@"Users\you\OneDrive\notes.txt", MB)
            .File(@"Users\you\projects\a.txt", MB)
            .File(@"Users\Public\shared.txt", MB), labeler);

        void Check()
        {
            Assert.False(Selection.CanSelect(Find(root, "Users")));
            Assert.False(Selection.CanSelect(Find(root, @"Users\you")));
            Assert.False(Selection.CanSelect(Find(root, @"Users\you\OneDrive")));
            Assert.False(Selection.CanSelect(Find(root, @"Users\you\OneDrive\Documents")));
            Assert.True(Selection.CanSelect(Find(root, @"Users\you\OneDrive\notes.txt")));
            Assert.True(Selection.CanSelect(Find(root, @"Users\you\projects")));
            Assert.True(Selection.CanSelect(Find(root, @"Users\Public")));
        }

        Check();
        TreeLabeler.Apply(root, labeler); // a reopened scan is labeled again
        Check();
    }

    [Fact]
    public async Task CouldNotRead_folder_cannot_be_selected()
    {
        var root = await SampleAsync();

        Assert.False(Selection.CanSelect(Find(root, @"Users\you\Locked")));
    }

    // Ticking a folder above it would recycle the unreadable folder, whose contents nobody has seen.
    [Fact]
    public async Task A_folder_holding_an_unreadable_folder_cannot_be_selected()
    {
        var root = await SampleAsync();

        Assert.True(Find(root, @"Users\you").HoldsUnreadable);
        Assert.False(Selection.CanSelect(Find(root, @"Users\you")));
        Assert.False(Selection.CanSelect(Find(root, "Users")));
        Assert.True(Selection.CanSelect(Find(root, @"Users\you\Documents")));
        Assert.False(Find(root, @"Users\you\Documents").HoldsUnreadable);
    }

    [Fact]
    public async Task Space_it_could_not_read_cannot_be_selected()
    {
        var root = await SampleAsync(expectedBytes: 20 * GB);

        var unreadable = root.Children.Single(c => c.Kind == NodeKind.UnreadableSpace);

        Assert.False(Selection.CanSelect(unreadable));
    }

    [Fact]
    public async Task Selected_folder_covers_children()
    {
        var root = await SampleAsync();
        var selection = new Selection();

        Assert.True(selection.TryAdd(Find(root, @"Users\you\AppData")));

        Assert.True(selection.IsSelected(Find(root, @"Users\you\AppData\Local\npm-cache")));
        Assert.True(selection.IsSelected(Find(root, @"Users\you\AppData\Local\npm-cache\x.bin")));
        Assert.False(selection.IsSelected(Find(root, @"Users\you\Documents")));
        Assert.False(selection.IsSelected(Find(root, @"Users\you"))); // a parent isn't selected by its child
    }

    [Fact]
    public async Task Child_of_selected_folder_is_not_counted_twice()
    {
        var root = await SampleAsync();
        var selection = new Selection();
        var appData = Find(root, @"Users\you\AppData");

        selection.TryAdd(appData);
        Assert.True(selection.TryAdd(Find(root, @"Users\you\AppData\Local\npm-cache"))); // already covered

        Assert.Equal(1, selection.Count);
        Assert.Equal(appData.SizeOnDisk, selection.TotalSize);
    }

    [Fact]
    public async Task Selecting_parent_absorbs_selected_children()
    {
        var root = await SampleAsync();
        var selection = new Selection();
        var local = Find(root, @"Users\you\AppData\Local");

        selection.TryAdd(Find(root, @"Users\you\AppData\Local\npm-cache"));
        selection.TryAdd(Find(root, @"Users\you\AppData\Local\Temp"));
        selection.TryAdd(local);

        Assert.Equal(1, selection.Count);
        Assert.Equal(local.SizeOnDisk, selection.TotalSize);
    }

    [Fact]
    public async Task Design_example_totals()
    {
        var root = await SampleAsync();
        var selection = new Selection();

        selection.TryAdd(Find(root, @"Users\you\AppData\Local\npm-cache"));
        selection.TryAdd(Find(root, @"Users\you\AppData\Local\Temp"));
        selection.TryAdd(Find(root, @"Users\you\Documents\report_v1.docx"));

        Assert.Equal(3, selection.Count);
        Assert.Equal("9.3 GB", ByteSize.Format(selection.TotalSize));
    }

    [Fact]
    public async Task Remove_and_clear()
    {
        var root = await SampleAsync();
        var selection = new Selection();
        var npm = Find(root, @"Users\you\AppData\Local\npm-cache");
        selection.TryAdd(npm);
        selection.TryAdd(Find(root, @"Users\you\Documents"));

        selection.Remove(npm);
        Assert.Equal(1, selection.Count);
        Assert.False(selection.IsSelected(npm));

        selection.Clear();
        Assert.Equal(0, selection.Count);
        Assert.Equal(0, selection.TotalSize);
    }

    [Fact]
    public async Task Items_that_become_unselectable_are_dropped()
    {
        // During a live scan a ticked folder can turn out to hold a System item that was found after the tick.
        var root = await SampleAsync();
        var selection = new Selection();
        var documents = Find(root, @"Users\you\Documents");
        var temp = Find(root, @"Users\you\AppData\Local\Temp");
        Assert.True(selection.TryAdd(documents));
        Assert.True(selection.TryAdd(temp));

        TreeLabeler.Apply(root, new StubLabeler(@"C:\Windows", @"C:\Users\you\Documents\report_v1.docx"));

        Assert.Equal(1, selection.RemoveUnselectable());
        Assert.False(selection.IsSelected(documents));
        Assert.True(selection.IsSelected(temp));
        Assert.Equal(1, selection.Count);
        Assert.Equal(0, selection.RemoveUnselectable());
    }

    [Fact]
    public async Task Another_accounts_folder_cannot_be_selected()
    {
        var labeler = new LabelEngine(RuleSet.LoadBuiltIn(), TestFolders.You, []);
        var root = await RootOf(new FakeDrive()
            .File(@"Users\sam\Videos\holiday.mp4", 900 * MB)
            .File(@"Users\sam\AppData\Local\Temp\x.tmp", MB)
            .File(@"Users\you\Videos\mine.mp4", MB), labeler);

        Assert.False(Selection.CanSelect(Find(root, @"Users\sam")));
        Assert.False(Selection.CanSelect(Find(root, @"Users\sam\Videos\holiday.mp4")));
        Assert.False(Selection.CanSelect(Find(root, @"Users\sam\AppData\Local\Temp\x.tmp")));
        Assert.False(new Selection().TryAdd(Find(root, @"Users\sam\Videos")));
        Assert.True(Selection.CanSelect(Find(root, @"Users\you\Videos\mine.mp4")));

        TreeLabeler.Apply(root, labeler); // a reopened scan is labeled again
        Assert.False(Selection.CanSelect(Find(root, @"Users\sam\Videos\holiday.mp4")));
    }
}
