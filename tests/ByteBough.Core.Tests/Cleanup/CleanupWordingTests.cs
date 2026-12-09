using ByteBough.Core.Cleanup;

namespace ByteBough.Core.Tests.Cleanup;

public class CleanupWordingTests
{
    private const long MB = 1_048_576;
    private const long GB = 1024 * MB;
    private const string Archive = @"E:\Archive";

    private static long Gb(double gb) => (long)(gb * GB);

    private static readonly CleanupItem OldBackup = new("old-backup.vhdx", [], 18 * GB);

    [Fact]
    public void Step_1_wording()
    {
        Assert.Equal("Step 1 of 2", CleanupWording.Step1);
        Assert.Equal("Clean up 5 items (10.7 GB)", CleanupWording.Step1Title(5, Gb(10.7)));
        Assert.Equal("Clean up 1 item (6.1 GB)", CleanupWording.Step1Title(1, Gb(6.1)));
        Assert.Equal("Untick anything you want to keep", CleanupWording.Step1Hint);
        Assert.Equal("Where should they go?", CleanupWording.WhereTo);
        Assert.Equal("Move to Recycle Bin", CleanupWording.RecycleBinChoice);
        Assert.Equal(" · you can restore them later", CleanupWording.RecycleBinChoiceNote);
        Assert.Equal("Move to another folder", CleanupWording.FolderChoice);
        Assert.Equal("Choose folder…", CleanupWording.ChooseFolder);
        Assert.Equal("Cancel", CleanupWording.Cancel);
        Assert.Equal("Continue", CleanupWording.Continue);
    }

    [Theory]
    [InlineData(PrecheckProblem.TooBigForRecycleBin, "old-backup.vhdx (18 GB) is too big for the Recycle Bin. It will be skipped, not deleted permanently.")]
    [InlineData(PrecheckProblem.NoRecycleBinOnDrive, "old-backup.vhdx (18 GB) is on a drive without a Recycle Bin. It will be skipped, not deleted permanently.")]
    [InlineData(PrecheckProblem.NetworkDrive, "old-backup.vhdx (18 GB) is on a network drive. It will be skipped, not deleted permanently.")]
    [InlineData(PrecheckProblem.Gone, "old-backup.vhdx (18 GB) no longer exists.")]
    public void Problem_wording(PrecheckProblem problem, string expected)
    {
        Assert.Equal(expected, CleanupWording.Problem(new Precheck(OldBackup, problem)));
        Assert.Equal("Skip it", CleanupWording.SkipIt);
    }

    [Fact]
    public void Not_enough_space_wording() =>
        Assert.Equal(@"There isn't enough free space in E:\Archive (needs 10.7 GB).", CleanupWording.NotEnoughSpace(Archive, Gb(10.7)));

    [Fact]
    public void Step_2_wording_for_the_Recycle_Bin()
    {
        Assert.Equal("Step 2 of 2", CleanupWording.Step2);
        Assert.Equal("Move 5 items (10.7 GB) to the Recycle Bin?", CleanupWording.ConfirmTitle(CleanupDestination.RecycleBin, null, 5, Gb(10.7)));
        Assert.Equal("Move 1 item (6.1 GB) to the Recycle Bin?", CleanupWording.ConfirmTitle(CleanupDestination.RecycleBin, null, 1, Gb(6.1)));
        Assert.Equal("They stay in the Recycle Bin until you empty it, so you can still restore them.",
            CleanupWording.ConfirmBody(CleanupDestination.RecycleBin));
        Assert.Equal("Every change is written to History.", CleanupWording.ConfirmNote);
        Assert.Equal("Back", CleanupWording.Back);
        Assert.Equal("Yes, move to Recycle Bin", CleanupWording.ConfirmButton(CleanupDestination.RecycleBin));
    }

    [Fact]
    public void Step_2_wording_for_a_folder()
    {
        Assert.Equal(@"Move 5 items (10.7 GB) to E:\Archive?", CleanupWording.ConfirmTitle(CleanupDestination.Folder, Archive, 5, Gb(10.7)));
        Assert.Equal(@"Move 1 item (6.1 GB) to E:\Archive?", CleanupWording.ConfirmTitle(CleanupDestination.Folder, Archive, 1, Gb(6.1)));
        Assert.Equal("Moves to another drive copy everything first, and remove the originals only after every copy succeeds.",
            CleanupWording.ConfirmBody(CleanupDestination.Folder));
        Assert.Equal("Yes, move them", CleanupWording.ConfirmButton(CleanupDestination.Folder));
    }

    // Five items cleaned and old-backup.vhdx skipped, like the design.
    private static (List<CleanupItem> Items, List<ItemOutcome> Outcomes) DesignResult(OutcomeKind done)
    {
        var items = new List<CleanupItem>
        {
            new("npm cache", [], Gb(6.1) - 2 * MB),
            new("Windows temp files", [], Gb(3.2)),
            new("Chrome cache", [], Gb(1.4)),
            new("report_v1.docx … report_v12.docx", [], 38 * MB),
            new("Resume_final.pdf, Resume_final2.pdf", [], 3 * MB - 1),
            OldBackup,
        };
        var outcomes = items.Take(5).Select(i => new ItemOutcome(i, @"C:\" + i.Title, done, i.Size)).ToList();
        outcomes.Add(new ItemOutcome(OldBackup, @"C:\old-backup.vhdx", OutcomeKind.SkippedTooBig, OldBackup.Size));
        return (items, outcomes);
    }

    [Fact]
    public void Result_wording_for_the_Recycle_Bin()
    {
        var (items, outcomes) = DesignResult(OutcomeKind.Recycled);

        var summary = CleanupSummary.From(items, outcomes);

        Assert.Equal("Freed 10.7 GB on C:", CleanupWording.ResultTitle(CleanupDestination.RecycleBin, null, @"C:\", summary));
        Assert.Equal("5 items moved to the Recycle Bin · 1 skipped", CleanupWording.ResultSubtitle(CleanupDestination.RecycleBin, null, summary));
        Assert.Equal("The green part is what you freed. Space comes back fully once you empty the Recycle Bin.", CleanupWording.RecycleBinNote);
        Assert.Equal(
            ["In Recycle Bin", "In Recycle Bin", "In Recycle Bin", "In Recycle Bin", "In Recycle Bin", "Skipped: too big for Recycle Bin"],
            summary.Rows.Select(r => CleanupWording.Chip(r.Kind)));
    }

    [Fact]
    public void Result_wording_for_a_folder()
    {
        var (items, outcomes) = DesignResult(OutcomeKind.Moved);

        var summary = CleanupSummary.From(items, outcomes);

        Assert.Equal(@"Moved 10.7 GB to E:\Archive", CleanupWording.ResultTitle(CleanupDestination.Folder, Archive, @"C:\", summary));
        Assert.Equal("5 items moved · 1 skipped", CleanupWording.ResultSubtitle(CleanupDestination.Folder, Archive, summary));
    }

    [Fact]
    public void Result_wording_for_one_item_and_nothing_skipped()
    {
        var item = new CleanupItem("npm cache", [], Gb(6.1));
        var summary = CleanupSummary.From([item], [new ItemOutcome(item, @"C:\npm-cache", OutcomeKind.Recycled, item.Size)]);

        Assert.Equal("Freed 6.1 GB on C:", CleanupWording.ResultTitle(CleanupDestination.RecycleBin, null, "C:", summary));
        Assert.Equal("1 item moved to the Recycle Bin", CleanupWording.ResultSubtitle(CleanupDestination.RecycleBin, null, summary));
        Assert.Equal("1 item moved", CleanupWording.ResultSubtitle(CleanupDestination.Folder, Archive, summary));
    }

    [Fact]
    public void Result_wording_when_nothing_was_done()
    {
        var items = Enumerable.Range(1, 5).Select(i => new CleanupItem($"file{i}.iso", [], 5 * GB)).ToList();
        var outcomes = items.Select(i => new ItemOutcome(i, @"\\nas\share\" + i.Title, OutcomeKind.SkippedNetworkDrive, i.Size)).ToList();

        var summary = CleanupSummary.From(items, outcomes);

        Assert.Equal("Nothing was cleaned up", CleanupWording.ResultTitle(CleanupDestination.RecycleBin, null, @"C:\", summary));
        Assert.Equal("5 items skipped", CleanupWording.ResultSubtitle(CleanupDestination.RecycleBin, null, summary));
        Assert.Equal("Nothing was moved", CleanupWording.ResultTitle(CleanupDestination.Folder, Archive, @"C:\", summary));
        Assert.Equal("5 items skipped", CleanupWording.ResultSubtitle(CleanupDestination.Folder, Archive, summary));
    }

    [Fact]
    public void Result_wording_when_a_copy_failed()
    {
        var items = Enumerable.Range(1, 4).Select(i => new CleanupItem($"video{i}.mp4", [], GB)).ToList();
        var outcomes = items.Take(3)
            .Select(i => new ItemOutcome(i, @"C:\Videos\" + i.Title, OutcomeKind.CopiedOriginalKept, i.Size, @"E:\Archive\" + i.Title))
            .Append(new ItemOutcome(items[3], @"C:\Videos\video4.mp4", OutcomeKind.Failed, GB, Detail: "The disk is full."))
            .ToList();

        var summary = CleanupSummary.From(items, outcomes);

        Assert.Equal("Nothing was moved", CleanupWording.ResultTitle(CleanupDestination.Folder, Archive, @"C:\", summary));
        Assert.Equal(@"One copy failed, so every original was kept. 3 copies are in E:\Archive.",
            CleanupWording.ResultSubtitle(CleanupDestination.Folder, Archive, summary));
        Assert.Equal(0, summary.Freed);
    }

    // The copy-failed wording needs a kept copy: without one, nothing says a copy (not a rename) was tried.
    [Fact]
    public void Result_wording_with_one_copy_kept_or_none()
    {
        var items = Enumerable.Range(1, 3).Select(i => new CleanupItem($"video{i}.mp4", [], GB)).ToList();
        var noneKept = items.Select(i => new ItemOutcome(i, @"C:\Videos\" + i.Title, OutcomeKind.Failed, GB)).ToList();
        var oneKept = new List<ItemOutcome>
        {
            new(items[0], @"C:\Videos\video1.mp4", OutcomeKind.CopiedOriginalKept, GB, @"E:\Archive\video1.mp4"),
            new(items[1], @"C:\Videos\video2.mp4", OutcomeKind.Failed, GB),
            new(items[2], @"C:\Videos\video3.mp4", OutcomeKind.Failed, GB),
        };

        Assert.Equal("3 items skipped", CleanupWording.ResultSubtitle(CleanupDestination.Folder, Archive, CleanupSummary.From(items, noneKept)));
        Assert.Equal(@"2 copies failed, so every original was kept. 1 copy is in E:\Archive.",
            CleanupWording.ResultSubtitle(CleanupDestination.Folder, Archive, CleanupSummary.From(items, oneKept)));
    }

    [Fact]
    public void An_item_partly_cleaned_shows_what_stopped_it_and_frees_what_moved()
    {
        var item = new CleanupItem("report_v1.docx … report_v3.docx", [], 3 * MB);
        var outcomes = new List<ItemOutcome>
        {
            new(item, @"C:\Docs\report_v1.docx", OutcomeKind.Recycled, MB),
            new(item, @"C:\Docs\report_v2.docx", OutcomeKind.InUse, MB),
            new(item, @"C:\Docs\report_v3.docx", OutcomeKind.Recycled, MB),
        };

        var summary = CleanupSummary.From([item], outcomes);

        var row = Assert.Single(summary.Rows);
        Assert.Equal(OutcomeKind.InUse, row.Kind);
        Assert.True(row.Partly);
        Assert.Equal(2 * MB, row.Size); // what went, not the whole item
        Assert.Equal(0, summary.Done);
        Assert.Equal(1, summary.Partly);
        Assert.Equal(0, summary.Skipped);
        Assert.Equal(2 * MB, summary.Freed);
        Assert.True(summary.AnythingWent);

        // Something went, so the Result page must not say nothing happened.
        Assert.Equal("Freed 2.0 MB on C:", CleanupWording.ResultTitle(CleanupDestination.RecycleBin, null, @"C:\", summary));
        Assert.Equal("1 item partly moved to the Recycle Bin", CleanupWording.ResultSubtitle(CleanupDestination.RecycleBin, null, summary));
        Assert.Equal(@"Moved 2.0 MB to E:\Archive", CleanupWording.ResultTitle(CleanupDestination.Folder, Archive, @"C:\", summary));
        Assert.Equal("1 item partly moved", CleanupWording.ResultSubtitle(CleanupDestination.Folder, Archive, summary));
        Assert.Equal("Partly in Recycle Bin", CleanupWording.PartlyChip(CleanupDestination.RecycleBin));
        Assert.Equal("Partly moved", CleanupWording.PartlyChip(CleanupDestination.Folder));
    }

    [Fact]
    public void Result_wording_with_done_partly_and_skipped_items()
    {
        var items = Enumerable.Range(1, 4).Select(i => new CleanupItem($"folder{i}", [], 2 * MB)).ToList();
        var outcomes = new List<ItemOutcome>
        {
            new(items[0], @"C:\folder1", OutcomeKind.Recycled, 2 * MB),
            new(items[1], @"C:\folder2", OutcomeKind.Recycled, 2 * MB),
            new(items[2], @"C:\folder3\a", OutcomeKind.Recycled, MB),
            new(items[2], @"C:\folder3\b", OutcomeKind.InUse, MB),
            new(items[3], @"C:\folder4", OutcomeKind.NotFound, 2 * MB),
        };

        var summary = CleanupSummary.From(items, outcomes);

        Assert.Equal((2, 1, 1), (summary.Done, summary.Partly, summary.Skipped));
        Assert.Equal([false, false, true, false], summary.Rows.Select(r => r.Partly));
        Assert.Equal("Freed 5.0 MB on C:", CleanupWording.ResultTitle(CleanupDestination.RecycleBin, null, @"C:\", summary));
        Assert.Equal("2 items moved to the Recycle Bin · 1 partly · 1 skipped", CleanupWording.ResultSubtitle(CleanupDestination.RecycleBin, null, summary));
        Assert.Equal("2 items moved · 1 partly · 1 skipped", CleanupWording.ResultSubtitle(CleanupDestination.Folder, Archive, summary));
    }

    [Fact]
    public void An_item_with_no_outcome_was_cancelled()
    {
        var done = new CleanupItem("a.iso", [], GB);
        var notReached = new CleanupItem("b.iso", [], GB);

        var summary = CleanupSummary.From([done, notReached], [new ItemOutcome(done, @"C:\a.iso", OutcomeKind.Recycled, GB)]);

        Assert.Equal([OutcomeKind.Recycled, OutcomeKind.Cancelled], summary.Rows.Select(r => r.Kind));
    }

    [Theory]
    [InlineData(OutcomeKind.Recycled, "In Recycle Bin")]
    [InlineData(OutcomeKind.Moved, "Moved")]
    [InlineData(OutcomeKind.CopiedOriginalKept, "Copied, original kept")]
    [InlineData(OutcomeKind.SkippedTooBig, "Skipped: too big for Recycle Bin")]
    [InlineData(OutcomeKind.SkippedNoRecycleBin, "Skipped: no Recycle Bin on this drive")]
    [InlineData(OutcomeKind.SkippedNetworkDrive, "Skipped: network drive")]
    [InlineData(OutcomeKind.SkippedNeedsAdmin, "Skipped: needs admin")]
    [InlineData(OutcomeKind.InUse, "In use")]
    [InlineData(OutcomeKind.NotFound, "Not found")]
    [InlineData(OutcomeKind.Failed, "Failed")]
    [InlineData(OutcomeKind.Blocked, "Blocked: development build")]
    [InlineData(OutcomeKind.Cancelled, "Cancelled")]
    [InlineData(OutcomeKind.SkippedKeptCopyChanged, "Skipped: the copy being kept changed")]
    public void Chip_wording(OutcomeKind kind, string chip) => Assert.Equal(chip, CleanupWording.Chip(kind));

    [Fact]
    public void Progress_names_the_item_being_moved()
    {
        Assert.Equal("Moving 3 of 5 · npm cache", CleanupWording.Running(new CleanupProgress(2, 5, "npm cache")));
        Assert.Equal("Moving 1 of 1 · old-backup.vhdx", CleanupWording.Running(new CleanupProgress(0, 1, "old-backup.vhdx")));
        Assert.Equal("Moving 5 of 5", CleanupWording.Running(new CleanupProgress(5, 5, "")));
    }

    [Fact]
    public void Too_big_note_wording()
    {
        Assert.Equal("1 item (18 GB) is too big for the Recycle Bin, so it's left out. You can change this in Settings.",
            CleanupWording.TooBigNote(1, 18 * GB));
        Assert.Equal("3 items (40 GB) are too big for the Recycle Bin, so they're left out. You can change this in Settings.",
            CleanupWording.TooBigNote(3, 40 * GB));
    }

    [Fact]
    public void Default_folder_missing_wording()
    {
        Assert.Equal(@"Your default folder E:\Archive isn't available, so the Recycle Bin is picked.",
            CleanupWording.DefaultFolderMissing(Archive));
    }

    [Fact]
    public void Closing_during_a_clean_up_wording() =>
        Assert.Equal("ByteBough is still cleaning up. Wait for it to finish before closing.", CleanupWording.StillCleaningUp);
}
