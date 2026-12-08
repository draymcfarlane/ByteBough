namespace ByteBough.Core.Cleanup;

/// <summary>One row on the Result page: an item and the chip it shows.</summary>
public sealed record ItemResult(CleanupItem Item, OutcomeKind Kind, long Size);

/// <summary>
/// Counts for the Result page. An item is done only when every path in it was recycled or moved; otherwise its
/// chip shows the first thing that stopped it, and it counts as skipped. Freed counts every path that went.
/// </summary>
public sealed record CleanupSummary(IReadOnlyList<ItemResult> Rows, int Done, int Skipped, long Freed, int CopiesKept, int CopiesFailed)
{
    public static CleanupSummary From(IReadOnlyList<CleanupItem> items, IReadOnlyList<ItemOutcome> outcomes)
    {
        var rows = items.Select(item =>
        {
            var mine = outcomes.Where(o => ReferenceEquals(o.Item, item)).ToList();
            var kind = mine.Count == 0
                ? OutcomeKind.Cancelled // never reached
                : mine.FirstOrDefault(o => !IsDone(o.Kind))?.Kind ?? mine[0].Kind;
            return new ItemResult(item, kind, item.Size);
        }).ToList();

        var done = rows.Count(r => IsDone(r.Kind));
        return new CleanupSummary(
            rows,
            done,
            rows.Count - done,
            outcomes.Where(o => IsDone(o.Kind)).Sum(o => o.Size),
            outcomes.Count(o => o.Kind == OutcomeKind.CopiedOriginalKept),
            outcomes.Count(o => o.Kind == OutcomeKind.Failed));
    }

    public static bool IsDone(OutcomeKind kind) => kind is OutcomeKind.Recycled or OutcomeKind.Moved;
}
