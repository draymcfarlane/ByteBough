namespace ByteBough.Core.Cleanup;

/// <summary>
/// One row on the Result page: an item and the chip it shows. <see cref="Partly"/> means some of its paths went and
/// some didn't: <see cref="Kind"/> is then the first thing that stopped the rest, and <see cref="Size"/> is what went.
/// </summary>
public sealed record ItemResult(CleanupItem Item, OutcomeKind Kind, long Size, bool Partly = false);

/// <summary>
/// Counts for the Result page. An item is done when every path in it was recycled or moved, partly done when only
/// some were, and skipped when none were; a skipped item's chip shows the first thing that stopped it. Freed counts
/// every path that went.
/// </summary>
public sealed record CleanupSummary(IReadOnlyList<ItemResult> Rows, int Done, int Skipped, long Freed, int CopiesKept, int CopiesFailed, int Partly = 0)
{
    /// <summary>At least one path was recycled or moved.</summary>
    public bool AnythingWent => Done + Partly > 0;

    public static CleanupSummary From(IReadOnlyList<CleanupItem> items, IReadOnlyList<ItemOutcome> outcomes)
    {
        var rows = items.Select(item =>
        {
            var mine = outcomes.Where(o => ReferenceEquals(o.Item, item)).ToList();
            if (mine.Count == 0)
            {
                return new ItemResult(item, OutcomeKind.Cancelled, item.Size); // never reached
            }

            var stopped = mine.FirstOrDefault(o => !IsDone(o.Kind));
            if (stopped is null)
            {
                return new ItemResult(item, mine[0].Kind, item.Size);
            }

            var went = mine.Where(o => IsDone(o.Kind)).ToList();
            return went.Count == 0
                ? new ItemResult(item, stopped.Kind, item.Size)
                : new ItemResult(item, stopped.Kind, went.Sum(o => o.Size), Partly: true);
        }).ToList();

        var done = rows.Count(r => IsDone(r.Kind));
        var partly = rows.Count(r => r.Partly);
        return new CleanupSummary(
            rows,
            done,
            rows.Count - done - partly,
            outcomes.Where(o => IsDone(o.Kind)).Sum(o => o.Size),
            outcomes.Count(o => o.Kind == OutcomeKind.CopiedOriginalKept),
            outcomes.Count(o => o.Kind == OutcomeKind.Failed),
            partly);
    }

    public static bool IsDone(OutcomeKind kind) => kind is OutcomeKind.Recycled or OutcomeKind.Moved;
}
