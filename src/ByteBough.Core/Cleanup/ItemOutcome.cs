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
}

/// <summary>What happened to one path of an item. <paramref name="NewPath"/> is where a move put it.</summary>
public sealed record ItemOutcome(CleanupItem Item, string Path, OutcomeKind Kind, long Size, string? NewPath = null, string? Detail = null);

public readonly record struct CleanupProgress(int Done, int Total, string CurrentTitle);

/// <summary>Carries out a confirmed plan (Windows: the Recycle Bin, or a move). The only code that touches user files.</summary>
public interface ICleanupExecutor
{
    Task<IReadOnlyList<ItemOutcome>> RunAsync(CleanupPlan plan, IProgress<CleanupProgress> progress, CancellationToken ct);
}
