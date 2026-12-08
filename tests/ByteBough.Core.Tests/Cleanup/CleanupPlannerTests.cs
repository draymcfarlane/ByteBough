using ByteBough.Core.Cleanup;
using ByteBough.Core.Explorer;
using ByteBough.Core.Suggestions;
using ByteBough.Core.Tests.Suggestions;
using static ByteBough.Core.Tests.Suggestions.SuggestionsTestDrive;

namespace ByteBough.Core.Tests.Cleanup;

public class CleanupPlannerTests
{
    private readonly SuggestionsTestDrive _c = new();

    private async Task ScanAsync()
    {
        _c.Add(@"Users\you\Downloads\old-project\report_v1.docx", 2 * MB);
        _c.Add(@"Users\you\Downloads\old-project\report_v2.docx", 3 * MB);
        _c.Add(@"Users\you\Documents\photo.jpg", 4 * MB);
        _c.Add(@"Users\you\Documents\photo (1).jpg", 4 * MB);
        _c.Add(@"Windows\Web\wallpaper.jpg", 5 * MB);
        await _c.ScanAsync();
    }

    private SuggestionItem Row(string title, params string[] paths)
    {
        var nodes = paths.Select(_c.Node).ToList();
        return new SuggestionItem(title, "", nodes, nodes.Sum(n => n.SizeOnDisk));
    }

    private CleanupPlan ToFolder(string? folder, params string[] paths) =>
        new(paths.Select(p => new CleanupItem(p, [_c.Node(p)], _c.Node(p).SizeOnDisk)).ToList(), CleanupDestination.Folder, folder);

    [Fact]
    public async Task Item_inside_another_item_is_counted_once()
    {
        await ScanAsync();
        var ticks = new SuggestionTicks();
        ticks.Tick(Row("report_v1.docx", @"Users\you\Downloads\old-project\report_v1.docx"));
        ticks.Tick(Row("1 file", @"Users\you\Downloads\old-project"));
        ticks.Tick(Row("photo.jpg (2 copies)", @"Users\you\Documents\photo (1).jpg"));
        ticks.Tick(Row("photo (1).jpg", @"Users\you\Documents\photo (1).jpg"));

        var items = CleanupPlanner.FromTicks(ticks);

        Assert.Equal(["1 file", "photo.jpg (2 copies)"], items.Select(i => i.Title));
        Assert.Equal([_c.Node(@"Users\you\Downloads\old-project")], items[0].Nodes);
        Assert.Equal([5 * MB, 4 * MB], items.Select(i => i.Size));
    }

    // The review and the Result page show the title alone, so a duplicate row names only what goes:
    // "holiday.mov (3 copies)" there would read as all three going, kept copy included.
    [Fact]
    public async Task Duplicate_rows_are_titled_by_the_copies_that_go()
    {
        await ScanAsync();
        var both = Row("photo.jpg (3 copies)", @"Users\you\Documents\photo (1).jpg", @"Users\you\Downloads\old-project\report_v1.docx") with { CopiesOf = "photo.jpg" };
        var ticks = new SuggestionTicks();
        ticks.Tick(both);
        Assert.Equal("2 copies of photo.jpg", Assert.Single(CleanupPlanner.FromTicks(ticks)).Title);

        // One of its copies went with an earlier row, so this row removes only one.
        var first = new SuggestionTicks();
        first.Tick(Row("1 file", @"Users\you\Downloads\old-project"));
        first.Tick(both);
        Assert.Equal(["1 file", "1 copy of photo.jpg"], CleanupPlanner.FromTicks(first).Select(i => i.Title));
    }

    [Fact]
    public async Task Unselectable_nodes_never_enter_a_plan()
    {
        await ScanAsync();
        var ticks = new SuggestionTicks();
        ticks.Tick(Row("wallpaper.jpg (2 copies)", @"Windows\Web\wallpaper.jpg", @"Users\you\Documents\photo.jpg"));
        ticks.Tick(Row("Downloads", @"Users\you\Downloads"));

        var item = Assert.Single(CleanupPlanner.FromTicks(ticks));

        Assert.Equal([_c.Node(@"Users\you\Documents\photo.jpg")], item.Nodes);
        Assert.Equal(4 * MB, item.Size);
    }

    [Fact]
    public async Task Explorer_gives_one_item_per_ticked_node_largest_first()
    {
        await ScanAsync();
        var selection = new Selection();
        selection.TryAdd(_c.Node(@"Users\you\Documents\photo.jpg"));
        selection.TryAdd(_c.Node(@"Users\you\Downloads\old-project"));

        var items = CleanupPlanner.FromSelection(selection);

        Assert.Equal(["old-project", "photo.jpg"], items.Select(i => i.Title));
        Assert.Equal([5 * MB, 4 * MB], items.Select(i => i.Size));
    }

    [Theory]
    [InlineData(@"C:\Users\you\Downloads\old-project")]
    [InlineData(@"C:\Users\you\Downloads\old-project\Moved")]
    [InlineData(@"c:\users\YOU\downloads\OLD-PROJECT\moved\")]
    public async Task Folder_inside_a_moved_item_is_refused(string folder)
    {
        await ScanAsync();

        var problem = CleanupPlanner.CheckFolder(ToFolder(folder, @"Users\you\Downloads\old-project"));

        Assert.Equal("Pick a folder that isn't inside one of the items you're moving.", problem);
    }

    [Fact]
    public async Task Folder_an_item_is_already_in_is_refused()
    {
        await ScanAsync();

        var problem = CleanupPlanner.CheckFolder(ToFolder(@"C:\Users\you\Documents\", @"Users\you\Documents\photo.jpg"));

        Assert.Equal("photo.jpg is already in that folder. Pick another one.", problem);
    }

    [Fact]
    public async Task Moving_needs_a_folder()
    {
        await ScanAsync();

        Assert.Equal("Choose a folder to move them to.", CleanupPlanner.CheckFolder(ToFolder(null, @"Users\you\Documents\photo.jpg")));
        Assert.Equal("Choose a folder to move them to.", CleanupPlanner.CheckFolder(ToFolder(" ", @"Users\you\Documents\photo.jpg")));
    }

    [Fact]
    public async Task Another_folder_or_the_Recycle_Bin_is_fine()
    {
        await ScanAsync();
        var toArchive = ToFolder(@"E:\Archive", @"Users\you\Downloads\old-project", @"Users\you\Documents\photo.jpg");

        Assert.Null(CleanupPlanner.CheckFolder(toArchive));
        Assert.Null(CleanupPlanner.CheckFolder(toArchive with { Destination = CleanupDestination.RecycleBin, Folder = null }));
        Assert.Null(CleanupPlanner.CheckFolder(ToFolder(@"C:\Users\you\Downloads\old-project-2", @"Users\you\Downloads\old-project")));
    }

    [Fact]
    public async Task Step_2_total_leaves_out_skipped_items()
    {
        await ScanAsync();
        var selection = new Selection();
        selection.TryAdd(_c.Node(@"Users\you\Downloads\old-project"));
        selection.TryAdd(_c.Node(@"Users\you\Documents\photo.jpg"));
        selection.TryAdd(_c.Node(@"Users\you\Documents\photo (1).jpg"));
        var items = CleanupPlanner.FromSelection(selection);
        Precheck[] prechecks = [new(items[0], PrecheckProblem.TooBigForRecycleBin), new(items[1], PrecheckProblem.None)];

        var toAct = CleanupPlanner.ToAct(items, prechecks);

        Assert.Equal(items.Skip(1), toAct);
        Assert.Equal("Move 2 items (8.0 MB) to the Recycle Bin?",
            CleanupWording.ConfirmTitle(CleanupDestination.RecycleBin, null, toAct.Count, toAct.Sum(i => i.Size)));
    }

    [Theory]
    [InlineData(PrecheckProblem.TooBigForRecycleBin, OutcomeKind.SkippedTooBig)]
    [InlineData(PrecheckProblem.NoRecycleBinOnDrive, OutcomeKind.SkippedNoRecycleBin)]
    [InlineData(PrecheckProblem.NetworkDrive, OutcomeKind.SkippedNetworkDrive)]
    [InlineData(PrecheckProblem.Gone, OutcomeKind.NotFound)]
    public void A_problem_still_ticked_at_step_2_is_skipped_with_its_chip(PrecheckProblem problem, OutcomeKind outcome) =>
        Assert.Equal(outcome, CleanupPlanner.SkipOutcome(problem));

    private static readonly CleanupItem Cache = new("npm cache", [], 6 * MB);
    private static readonly CleanupItem Backup = new("old-backup.vhdx", [], 18_000 * MB);
    private static readonly CleanupItem Report = new("report_v1.docx", [], 2 * MB);

    private static readonly Precheck[] TooBigBackup =
        [new(Cache, PrecheckProblem.None), new(Backup, PrecheckProblem.TooBigForRecycleBin), new(Report, PrecheckProblem.None)];

    [Fact]
    public void Too_big_items_are_left_out_up_front_when_the_setting_is_on()
    {
        var leftOut = CleanupPlanner.LeftOutUpFront(TooBigBackup, CleanupDestination.RecycleBin, skipTooBig: true);

        Assert.Equal([Backup], leftOut.Select(p => p.Item));
    }

    [Fact]
    public void Too_big_items_keep_their_warning_when_the_setting_is_off()
    {
        Assert.Empty(CleanupPlanner.LeftOutUpFront(TooBigBackup, CleanupDestination.RecycleBin, skipTooBig: false));
    }

    [Fact]
    public void Moving_to_a_folder_leaves_nothing_out_for_size()
    {
        Precheck[] prechecks = [new(Backup, PrecheckProblem.TooBigForRecycleBin), new(Report, PrecheckProblem.NoRecycleBinOnDrive)];

        Assert.Empty(CleanupPlanner.LeftOutUpFront(prechecks, CleanupDestination.Folder, skipTooBig: true));
    }

    [Fact]
    public void Only_too_big_items_are_left_out_up_front()
    {
        Precheck[] prechecks = [new(Report, PrecheckProblem.NoRecycleBinOnDrive), new(Cache, PrecheckProblem.Gone)];

        Assert.Empty(CleanupPlanner.LeftOutUpFront(prechecks, CleanupDestination.RecycleBin, skipTooBig: true));
    }

    [Fact]
    public void Step_1_title_counts_only_what_will_go()
    {
        Assert.Equal("Clean up 2 items (8.0 MB)", CleanupPlanner.Step1Title([Cache, Backup, Report], TooBigBackup));
    }

    [Fact]
    public void Step_1_title_counts_items_that_only_wait_for_room()
    {
        // Too little room blocks Continue until you untick something or pick another folder; nothing is skipped,
        // so the title mustn't drop to "Clean up 0 items" meanwhile.
        Precheck[] prechecks = [new(Cache, PrecheckProblem.NotEnoughSpace), new(Report, PrecheckProblem.NotEnoughSpace)];

        Assert.Equal("Clean up 2 items (8.0 MB)", CleanupPlanner.Step1Title([Cache, Report], prechecks));
    }
}
