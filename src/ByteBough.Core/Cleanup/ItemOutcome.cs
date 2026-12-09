namespace ByteBough.Core.Cleanup;

/// <summary>What happened to one path. Each has a chip on the Result page (CleanupWording.Chip).</summary>
public enum OutcomeKind
{
    Recycled,
    Moved,

    /// <summary>Copied to the folder, but the original stays because another copy failed (safety rule 4).</summary>
    CopiedOriginalKept,

    SkippedTooBig,
    SkippedNoRecycleBin,
    SkippedNetworkDrive,
    SkippedNeedsAdmin,
    InUse,
    NotFound,
    Failed,

    /// <summary>Outside the playground in a development build (CleanupLock).</summary>
    Blocked,

    Cancelled,

    /// <summary>A duplicate left alone because the copy being kept is gone or changed since the scan.</summary>
    SkippedKeptCopyChanged,
}

/// <summary>What happened to one path of an item. <paramref name="NewPath"/> is where a move put it.</summary>
public sealed record ItemOutcome(CleanupItem Item, string Path, OutcomeKind Kind, long Size, string? NewPath = null, string? Detail = null);

/// <summary>
/// How far a clean-up is: the row being cleaned now (<paramref name="Done"/> rows are finished) of
/// <paramref name="Total"/>, for "Moving 3 of 5 · npm cache"; and <see cref="Fraction"/> of all their paths, for the
/// progress bar, since one row can hold hundreds of files.
/// </summary>
public readonly record struct CleanupProgress(int Done, int Total, string CurrentTitle)
{
    /// <summary>The share of paths done, from 0 to 1.</summary>
    public double Fraction { get; init; }
}

/// <summary>Carries out a confirmed plan (Windows: the Recycle Bin, or a move). The only code that touches user files.</summary>
public interface ICleanupExecutor
{
    Task<IReadOnlyList<ItemOutcome>> RunAsync(CleanupPlan plan, IProgress<CleanupProgress> progress, CancellationToken ct);
}
