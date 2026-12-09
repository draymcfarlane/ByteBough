using ByteBough.Core.Cleanup;

namespace ByteBough.Windows.Cleanup;

/// <summary>
/// Finds items the Recycle Bin can't take before Step 2, so they're called out and skipped, never deleted
/// (safety rule 2). The executor's guard still protects against anything these miss.
/// </summary>
public sealed class RecycleBinPrechecks(IVolumeInfo volumes) : ICleanupPrechecks
{
    public IReadOnlyList<Precheck> Check(CleanupPlan plan) => [.. plan.Items.SelectMany(CheckItem)];

    /// <summary>
    /// An item's problems. A problem with all of it (every path gone, or every path with the same problem) is one
    /// warning for the item. Otherwise each path with a problem gets its own warning, and the rest of the item still
    /// goes. A path that's gone while others remain is left to the executor, which reports it as "Not found".
    /// </summary>
    private IEnumerable<Precheck> CheckItem(CleanupItem item)
    {
        var paths = item.Nodes.Select(n => (Node: n, Problem: ProblemOf(n.FullPath, Math.Max(n.SizeOnDisk, n.LogicalSize)))).ToList();
        if (paths.All(p => p.Problem == PrecheckProblem.Gone))
        {
            return [new Precheck(item, PrecheckProblem.Gone)];
        }

        var bad = paths.Where(p => p.Problem is not (PrecheckProblem.None or PrecheckProblem.Gone)).ToList();
        if (bad.Count == 0)
        {
            return [new Precheck(item, PrecheckProblem.None)];
        }

        return bad.Count == paths.Count && bad.All(p => p.Problem == bad[0].Problem)
            ? [new Precheck(item, bad[0].Problem)]
            : bad.Select(p => new Precheck(item, p.Problem, p.Node, p.Node.SizeOnDisk));
    }

    /// <summary>One path's problem, if any.</summary>
    internal PrecheckProblem ProblemOf(string path, long size)
    {
        // Before anything that touches the disk: asking a network path whether it exists can hang.
        if (volumes.IsNetwork(path))
        {
            return PrecheckProblem.NetworkDrive;
        }

        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return PrecheckProblem.Gone;
        }

        if (volumes.IsRemovable(path))
        {
            return PrecheckProblem.NoRecycleBinOnDrive;
        }

        var limits = volumes.VolumeId(path) is { } volume ? volumes.RecycleBin(volume) : null;
        if (limits is { NukeOnDelete: true })
        {
            return PrecheckProblem.NoRecycleBinOnDrive;
        }

        return limits is { MaxCapacityBytes: { } max } && size > max ? PrecheckProblem.TooBigForRecycleBin : PrecheckProblem.None;
    }
}
