using ByteBough.Core.Cleanup;

namespace ByteBough.Windows.Cleanup;

/// <summary>
/// Finds items the Recycle Bin can't take before Step 2, so they're called out and skipped, never deleted
/// (safety rule 2). The executor's guard still protects against anything these miss.
/// </summary>
public sealed class RecycleBinPrechecks(IVolumeInfo volumes) : ICleanupPrechecks
{
    public IReadOnlyList<Precheck> Check(CleanupPlan plan) =>
        plan.Items
            .Select(item => new Precheck(item, ProblemOf(item.Nodes.Select(n => (n.FullPath, Math.Max(n.SizeOnDisk, n.LogicalSize))).ToList())))
            .ToList();

    /// <summary>
    /// The first problem among an item's paths. An item counts as gone only when all of it is: if part remains,
    /// the executor reports the missing part as "Not found" and cleans the rest.
    /// </summary>
    internal PrecheckProblem ProblemOf(IReadOnlyList<(string Path, long Size)> paths)
    {
        // Before anything that touches the disk: asking a network path whether it exists can hang.
        if (paths.Any(p => volumes.IsNetwork(p.Path)))
        {
            return PrecheckProblem.NetworkDrive;
        }

        var present = paths.Where(p => File.Exists(p.Path) || Directory.Exists(p.Path)).ToList();
        if (present.Count == 0)
        {
            return PrecheckProblem.Gone;
        }

        foreach (var (path, size) in present)
        {
            if (volumes.IsRemovable(path))
            {
                return PrecheckProblem.NoRecycleBinOnDrive;
            }

            var limits = volumes.VolumeId(path) is { } volume ? volumes.RecycleBin(volume) : null;
            if (limits is { NukeOnDelete: true })
            {
                return PrecheckProblem.NoRecycleBinOnDrive;
            }

            if (limits is { MaxCapacityBytes: { } max } && size > max)
            {
                return PrecheckProblem.TooBigForRecycleBin;
            }
        }

        return PrecheckProblem.None;
    }
}
