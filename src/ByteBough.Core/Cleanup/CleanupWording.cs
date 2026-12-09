using System.Globalization;
using ByteBough.Core.Formatting;
using ByteBough.Core.Paths;

namespace ByteBough.Core.Cleanup;

/// <summary>Every string in the review dialog (designs 5 and 5b) and on the Result page (design 6).</summary>
public static class CleanupWording
{
    // Step 1
    public const string Step1 = "Step 1 of 2";
    public const string Step1Hint = "Untick anything you want to keep";
    public const string WhereTo = "Where should they go?";
    public const string RecycleBinChoice = "Move to Recycle Bin";
    public const string RecycleBinChoiceNote = " · you can restore them later";
    public const string FolderChoice = "Move to another folder";
    public const string ChooseFolder = "Choose folder…";
    public const string SkipIt = "Skip it";
    public const string Cancel = "Cancel";
    public const string Continue = "Continue";

    // Step 2
    public const string Step2 = "Step 2 of 2";
    public const string ConfirmNote = "Every change is written to History.";
    public const string Back = "Back";

    /// <summary>Closing the window while a clean-up runs: it waits instead (a move half done would leave copies).</summary>
    public const string StillCleaningUp = "ByteBough is still cleaning up. Wait for it to finish before closing.";

    // Result
    public const string RecycleBinNote = "The green part is what you freed. Space comes back fully once you empty the Recycle Bin.";

    private const string Skipped = "It will be skipped, not deleted permanently.";

    /// <summary>"Clean up 5 items (10.7 GB)".</summary>
    public static string Step1Title(int count, long size) => $"Clean up {Items(count)} ({ByteSize.Format(size)})";

    /// <summary>
    /// The warning under an item with a problem: "old-backup.vhdx (18 GB) is too big for the Recycle Bin. …". When
    /// it's one path of a row, it names that path and its own size.
    /// </summary>
    public static string Problem(Precheck precheck)
    {
        var what = $"{precheck.Node?.Name ?? precheck.Item.Title} ({ByteSize.Format(precheck.Size)})";
        return precheck.Problem switch
        {
            PrecheckProblem.TooBigForRecycleBin => $"{what} is too big for the Recycle Bin. {Skipped}",
            PrecheckProblem.NoRecycleBinOnDrive => $"{what} is on a drive without a Recycle Bin. {Skipped}",
            PrecheckProblem.NetworkDrive => $"{what} is on a network drive. {Skipped}",
            PrecheckProblem.Gone => $"{what} no longer exists.",
            _ => throw new ArgumentOutOfRangeException(nameof(precheck), precheck.Problem, "This problem has no per-item warning."),
        };
    }

    /// <summary>"There isn't enough free space in E:\Archive (needs 10.7 GB)."</summary>
    public static string NotEnoughSpace(string folder, long needed) =>
        $"There isn't enough free space in {folder} (needs {ByteSize.Format(needed)}).";

    /// <summary>"Move 5 items (10.7 GB) to the Recycle Bin?" or "Move 5 items (10.7 GB) to E:\Archive?"</summary>
    public static string ConfirmTitle(CleanupDestination destination, string? folder, int count, long size) =>
        $"Move {Items(count)} ({ByteSize.Format(size)}) to {Where(destination, folder)}?";

    public static string ConfirmBody(CleanupDestination destination) => destination == CleanupDestination.RecycleBin
        ? "They stay in the Recycle Bin until you empty it, so you can still restore them."
        : "Moves to another drive copy everything first, and remove the originals only after every copy succeeds.";

    public static string ConfirmButton(CleanupDestination destination) =>
        destination == CleanupDestination.RecycleBin ? "Yes, move to Recycle Bin" : "Yes, move them";

    /// <summary>While it runs: "Moving 3 of 5 · npm cache" (the one being moved now, counted from 1).</summary>
    public static string Running(CleanupProgress progress)
    {
        var count = string.Create(CultureInfo.InvariantCulture, $"Moving {Math.Min(progress.Done + 1, progress.Total)} of {progress.Total}");
        return string.IsNullOrEmpty(progress.CurrentTitle) ? count : $"{count} · {progress.CurrentTitle}";
    }

    /// <summary>"Freed 10.7 GB on C:", "Moved 10.7 GB to E:\Archive", or "Nothing was cleaned up" / "Nothing was moved".</summary>
    public static string ResultTitle(CleanupDestination destination, string? folder, string drive, CleanupSummary summary)
    {
        if (!summary.AnythingWent)
        {
            return destination == CleanupDestination.RecycleBin ? "Nothing was cleaned up" : "Nothing was moved";
        }

        var size = ByteSize.Format(summary.Freed);
        return destination == CleanupDestination.RecycleBin
            ? $"Freed {size} on {drive.TrimEnd(WinPath.Separator)}"
            : $"Moved {size} to {folder}";
    }

    /// <summary>"5 items moved to the Recycle Bin · 1 skipped", "5 items moved · 1 skipped", or why nothing moved.</summary>
    public static string ResultSubtitle(CleanupDestination destination, string? folder, CleanupSummary summary)
    {
        // A copy was made and then kept, so a move across drives stopped: every original stays (safety rule 4).
        if (destination == CleanupDestination.Folder && summary.CopiesKept > 0)
        {
            var failed = summary.CopiesFailed switch
            {
                0 => "Every original was kept.",
                1 => "One copy failed, so every original was kept.",
                var n => $"{CountFormat.Full(n)} copies failed, so every original was kept.",
            };
            var kept = summary.CopiesKept == 1 ? "1 copy is" : $"{CountFormat.Full(summary.CopiesKept)} copies are";
            return $"{failed} {kept} in {folder}.";
        }

        if (!summary.AnythingWent)
        {
            return $"{Items(summary.Skipped)} skipped";
        }

        var where = destination == CleanupDestination.RecycleBin ? " to the Recycle Bin" : "";
        var parts = new List<string>();
        if (summary.Done > 0)
        {
            parts.Add($"{Items(summary.Done)} moved{where}");
        }

        if (summary.Partly > 0)
        {
            parts.Add(summary.Done > 0 ? $"{CountFormat.Full(summary.Partly)} partly" : $"{Items(summary.Partly)} partly moved{where}");
        }

        if (summary.Skipped > 0)
        {
            parts.Add($"{CountFormat.Full(summary.Skipped)} skipped");
        }

        return string.Join(" · ", parts);
    }

    /// <summary>A duplicate row in the review and on the Result page: "2 copies of photo.jpg" (the kept one isn't counted).</summary>
    public static string CopiesOf(int count, string keptName) =>
        count == 1 ? $"1 copy of {keptName}" : $"{CountFormat.Full(count)} copies of {keptName}";

    /// <summary>The chip for an item where only some paths went; the log says what stopped the rest.</summary>
    public static string PartlyChip(CleanupDestination destination) =>
        destination == CleanupDestination.RecycleBin ? "Partly in Recycle Bin" : "Partly moved";

    public static string Chip(OutcomeKind kind) => kind switch
    {
        OutcomeKind.Recycled => "In Recycle Bin",
        OutcomeKind.Moved => "Moved",
        OutcomeKind.CopiedOriginalKept => "Copied, original kept",
        OutcomeKind.SkippedTooBig => "Skipped: too big for Recycle Bin",
        OutcomeKind.SkippedNoRecycleBin => "Skipped: no Recycle Bin on this drive",
        OutcomeKind.SkippedNetworkDrive => "Skipped: network drive",
        OutcomeKind.SkippedNeedsAdmin => "Skipped: needs admin",
        OutcomeKind.InUse => "In use",
        OutcomeKind.NotFound => "Not found",
        OutcomeKind.Failed => "Failed",
        OutcomeKind.Blocked => "Blocked: development build",
        OutcomeKind.Cancelled => "Cancelled",
        OutcomeKind.SkippedKeptCopyChanged => "Skipped: the copy being kept changed",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Step 1's one note for items left out up front: "1 item (18 GB) is too big for the Recycle Bin, so it's left out. …"</summary>
    public static string TooBigNote(int count, long size) => count == 1
        ? $"1 item ({ByteSize.Format(size)}) is too big for the Recycle Bin, so it's left out. You can change this in Settings."
        : $"{Items(count)} ({ByteSize.Format(size)}) are too big for the Recycle Bin, so they're left out. You can change this in Settings.";

    /// <summary>When Settings says to move to a folder that's gone (an unplugged drive, say), Step 1 starts on the Recycle Bin.</summary>
    public static string DefaultFolderMissing(string folder) =>
        $"Your default folder {folder} isn't available, so the Recycle Bin is picked.";

    private static string Items(int count) => count == 1 ? "1 item" : $"{CountFormat.Full(count)} items";

    private static string Where(CleanupDestination destination, string? folder) =>
        destination == CleanupDestination.RecycleBin ? "the Recycle Bin" : folder ?? "";
}
