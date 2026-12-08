using ByteBough.Core.Explorer;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using ByteBough.Core.Suggestions;

namespace ByteBough.Core.Cleanup;

/// <summary>
/// Turns what's ticked into the rows of a clean-up. Items that can't be ticked never get in (safety rule 3),
/// and anything inside another item, or in two suggestion rows, is cleaned and counted once.
/// </summary>
public static class CleanupPlanner
{
    public const string FolderInsideItem = "Pick a folder that isn't inside one of the items you're moving.";
    public const string NoFolder = "Choose a folder to move them to.";

    /// <summary>Explorer: one item per ticked node, largest first.</summary>
    public static IReadOnlyList<CleanupItem> FromSelection(Selection selection) =>
        SuggestionNodes.TopMost(selection.Nodes.Where(Selection.CanSelect))
            .OrderByDescending(n => n.SizeOnDisk)
            .ThenBy(n => n.FullPath, StringComparer.OrdinalIgnoreCase)
            .Select(n => new CleanupItem(n.Name, [n], n.SizeOnDisk))
            .ToList();

    /// <summary>
    /// Suggestions: one item per ticked row, in the order they were ticked. A node another row already has, or
    /// one inside another row's folder, stays with that row; a row left with nothing is dropped.
    /// </summary>
    public static IReadOnlyList<CleanupItem> FromTicks(SuggestionTicks ticks)
    {
        var rows = ticks.Items.Select(item => (Item: item, Nodes: item.Nodes.Where(Selection.CanSelect).ToList())).ToList();
        var unclaimed = new HashSet<ScanNode>(SuggestionNodes.TopMost(rows.SelectMany(r => r.Nodes)), ReferenceEqualityComparer.Instance);

        var items = new List<CleanupItem>();
        foreach (var (item, nodes) in rows)
        {
            var mine = nodes.Where(unclaimed.Remove).ToList();
            if (mine.Count > 0)
            {
                // The review and the Result page show the title alone, so a duplicate row names only what goes.
                var title = item.CopiesOf is { } kept ? CleanupWording.CopiesOf(mine.Count, kept) : item.Title;
                items.Add(new CleanupItem(title, mine, mine.Sum(n => n.SizeOnDisk)));
            }
        }

        return items;
    }

    /// <summary>What Step 2 acts on: the ticked items with no problem.</summary>
    public static IReadOnlyList<CleanupItem> ToAct(IReadOnlyList<CleanupItem> ticked, IReadOnlyList<Precheck> prechecks) =>
        ticked.Where(item => !prechecks.Any(p => ReferenceEquals(p.Item, item) && p.Problem != PrecheckProblem.None)).ToList();

    /// <summary>
    /// What Step 1 leaves out before the user sees it: with "Skip items too big for the Recycle Bin" on (Settings), an
    /// item the Recycle Bin can't take is unticked and counted in one note instead of warned about one by one. A folder
    /// has no size limit, so moving there leaves nothing out; other problems still get their own warning.
    /// </summary>
    public static IReadOnlyList<Precheck> LeftOutUpFront(IReadOnlyList<Precheck> prechecks, CleanupDestination destination, bool skipTooBig) =>
        destination == CleanupDestination.RecycleBin && skipTooBig
            ? prechecks.Where(p => p.Problem == PrecheckProblem.TooBigForRecycleBin).ToList()
            : [];

    /// <summary>
    /// "Clean up 2 items (8.0 MB)": counts only what will go, so a skipped item never inflates it. Too little room
    /// skips nothing (it keeps Continue disabled until you make room), so those items still count.
    /// </summary>
    public static string Step1Title(IReadOnlyList<CleanupItem> ticked, IReadOnlyList<Precheck> prechecks)
    {
        var going = ToAct(ticked, prechecks.Where(p => p.Problem != PrecheckProblem.NotEnoughSpace).ToList());
        return CleanupWording.Step1Title(going.Count, going.Sum(i => i.Size));
    }

    /// <summary>The Result page's chip for an item that was still ticked at Step 2 with a problem: it was left alone.</summary>
    public static OutcomeKind SkipOutcome(PrecheckProblem problem) => problem switch
    {
        PrecheckProblem.TooBigForRecycleBin => OutcomeKind.SkippedTooBig,
        PrecheckProblem.NoRecycleBinOnDrive => OutcomeKind.SkippedNoRecycleBin,
        PrecheckProblem.NetworkDrive => OutcomeKind.SkippedNetworkDrive,
        PrecheckProblem.Gone => OutcomeKind.NotFound,
        _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, "Only problems that skip an item have a skip chip."),
    };

    /// <summary>Why the chosen folder won't do for a move, or null when it's fine (or the items go to the Recycle Bin).</summary>
    public static string? CheckFolder(CleanupPlan plan)
    {
        if (plan.Destination != CleanupDestination.Folder)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(plan.Folder))
        {
            return NoFolder;
        }

        var folder = plan.Folder.Trim();
        var nodes = plan.Items.SelectMany(i => i.Nodes).ToList();

        // Moving a folder into itself can't work, and would leave copies inside what's being removed.
        if (nodes.Any(n => WinPath.IsSameOrUnder(folder, n.FullPath)))
        {
            return FolderInsideItem;
        }

        // Moving an item to where it already is would only rename it to "name (2)".
        var alreadyThere = nodes.FirstOrDefault(n => WinPath.GetParent(n.FullPath) is { } parent
            && string.Equals(parent.TrimEnd(WinPath.Separator), folder.TrimEnd(WinPath.Separator), StringComparison.OrdinalIgnoreCase));
        return alreadyThere is null ? null : $"{alreadyThere.Name} is already in that folder. Pick another one.";
    }
}
