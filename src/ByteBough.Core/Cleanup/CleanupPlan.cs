using ByteBough.Core.Scanning;

namespace ByteBough.Core.Cleanup;

/// <summary>Where cleaned-up items go. Never "delete": safety rule 2.</summary>
public enum CleanupDestination
{
    RecycleBin,
    Folder,
}

/// <summary>One row in the review dialog and on the Result page: a ticked Explorer item or a ticked suggestion.</summary>
public sealed record CleanupItem(string Title, IReadOnlyList<ScanNode> Nodes, long Size);

/// <summary>What to clean and where to. Executors act on one only after the second confirmation.</summary>
public sealed record CleanupPlan(IReadOnlyList<CleanupItem> Items, CleanupDestination Destination, string? Folder)
{
    /// <summary>The clean-up's id in the log: every line it writes, skipped items included, is one row in History.</summary>
    public string Batch { get; init; } = NewBatch();

    public static string NewBatch() => Guid.NewGuid().ToString("N");
}

/// <summary>Why the review dialog flags an item before anything happens.</summary>
public enum PrecheckProblem
{
    None,

    /// <summary>The item no longer exists.</summary>
    Gone,

    /// <summary>Bigger than the Recycle Bin can hold, so Windows would delete it outright.</summary>
    TooBigForRecycleBin,

    /// <summary>The Recycle Bin is off for the item's drive, or the drive has none (some removable drives).</summary>
    NoRecycleBinOnDrive,

    NetworkDrive,

    /// <summary>The chosen folder's drive can't hold everything being moved.</summary>
    NotEnoughSpace,
}

public sealed record Precheck(CleanupItem Item, PrecheckProblem Problem);

/// <summary>Looks for problems before Step 2 (Windows: Recycle Bin size and drive checks).</summary>
public interface ICleanupPrechecks
{
    IReadOnlyList<Precheck> Check(CleanupPlan plan);
}
