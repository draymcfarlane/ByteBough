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
                items.Add(new CleanupItem(title, mine, mine.Sum(n => n.SizeOnDisk)) { Keep = item.Keep });
            }
        }

        return items;
    }

    /// <summary>
    /// What Step 2 acts on: the ticked items without the paths that have a problem. An item whose problem is all of
    /// it is left out; an item that loses only some paths goes as a smaller item with the rest.
    /// </summary>
    public static IReadOnlyList<CleanupItem> ToAct(IReadOnlyList<CleanupItem> ticked, IReadOnlyList<Precheck> prechecks)
    {
        var items = new List<CleanupItem>();
        foreach (var item in ticked)
        {
            var problems = ProblemsOf(item, prechecks);
            if (problems.Count == 0)
            {
                items.Add(item);
            }
            else if (problems.All(p => p.Node is not null))
            {
                var rest = item.Nodes.Where(n => !problems.Any(p => ReferenceEquals(p.Node, n))).ToList();
                if (rest.Count > 0)
                {
                    items.Add(item with { Nodes = rest, Size = rest.Sum(n => n.SizeOnDisk) });
                }
            }
        }

        return items;
    }

    /// <summary>The paths still ticked at Step 2 with a problem: each is left alone, with its skip chip, on its own row.</summary>
    public static IReadOnlyList<ItemOutcome> Skipped(IReadOnlyList<CleanupItem> ticked, IReadOnlyList<Precheck> prechecks) =>
        ticked
            .SelectMany(item => ProblemsOf(item, prechecks))
            .SelectMany(p => (p.Node is { } node ? [node] : p.Item.Nodes)
                .Select(n => new ItemOutcome(p.Item, n.FullPath, SkipOutcome(p.Problem), n.SizeOnDisk)))
            .ToList();

    /// <summary>
    /// Puts each outcome on the row that was ticked. Step 2 can act on part of a row (<see cref="ToAct"/>); the Result
    /// page and History show the whole row, with what went and what was skipped.
    /// </summary>
    public static IReadOnlyList<ItemOutcome> ToTickedRows(IReadOnlyList<ItemOutcome> outcomes, IReadOnlyList<CleanupItem> ticked)
    {
        var rows = new Dictionary<string, CleanupItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in ticked)
        {
            foreach (var node in item.Nodes)
            {
                rows.TryAdd(node.FullPath, item);
            }
        }

        return outcomes
            .Select(o => rows.TryGetValue(o.Path, out var row) && !ReferenceEquals(row, o.Item) ? o with { Item = row } : o)
            .ToList();
    }

    /// <summary>The room a move needs, as the check counted it: "There isn't enough free space in E:\Archive (needs …)".</summary>
    public static long SpaceNeeded(IReadOnlyList<Precheck> prechecks) =>
        prechecks.Where(p => p.Problem == PrecheckProblem.NotEnoughSpace).Sum(p => p.Size);

    private static List<Precheck> ProblemsOf(CleanupItem item, IReadOnlyList<Precheck> prechecks) =>
        prechecks.Where(p => ReferenceEquals(p.Item, item) && p.Problem != PrecheckProblem.None).ToList();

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
