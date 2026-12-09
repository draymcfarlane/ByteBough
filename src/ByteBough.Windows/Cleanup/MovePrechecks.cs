using ByteBough.Core.Cleanup;
using ByteBough.Core.Scanning;

namespace ByteBough.Windows.Cleanup;

/// <summary>
/// Checks a move before Step 2: items that no longer exist, and whether the folder's drive has room for the items
/// that must be copied there. Items on the folder's own drive are renamed, which needs no space.
/// </summary>
public sealed class MovePrechecks(IVolumeInfo volumes) : ICleanupPrechecks
{
    public IReadOnlyList<Precheck> Check(CleanupPlan plan)
    {
        var folderVolume = plan.Folder is null ? null : volumes.VolumeId(plan.Folder);
        var checks = plan.Items.Select(item =>
        {
            var present = item.Nodes.Where(n => Exists(n.FullPath)).ToList();
            var copyBytes = present.Where(n => !IsRename(volumes, n.FullPath, folderVolume)).Sum(CopySize);
            return (Item: item, Gone: present.Count == 0, CopyBytes: copyBytes);
        }).ToList();

        var needed = checks.Sum(c => c.CopyBytes);
        var tooLittleRoom = plan.Folder is not null && needed > 0 && FreeBytesOrMax(plan.Folder) < needed;
        return checks
            .Select(c => new Precheck(c.Item,
                c.Gone ? PrecheckProblem.Gone
                : tooLittleRoom && c.CopyBytes > 0 ? PrecheckProblem.NotEnoughSpace
                : PrecheckProblem.None)
            {
                // What the warning cites: for too little room, what this item's copies need, as counted here.
                Size = tooLittleRoom && c.CopyBytes > 0 ? c.CopyBytes : c.Item.Size,
            })
            .ToList();
    }

    /// <summary>A path on the folder's own drive is renamed into it; anything else (or unknown) is copied.</summary>
    internal static bool IsRename(IVolumeInfo volumes, string path, string? folderVolume) =>
        folderVolume is not null && string.Equals(volumes.VolumeId(path), folderVolume, StringComparison.OrdinalIgnoreCase);

    /// <summary>What a copy of this item needs: the larger of its size on disk and its length (compressed files).</summary>
    internal static long CopySize(ScanNode node) => Math.Max(node.SizeOnDisk, node.LogicalSize);

    private long FreeBytesOrMax(string folder)
    {
        try
        {
            return volumes.FreeBytes(folder);
        }
        catch (IOException)
        {
            // Unknown: let it through. A copy that runs out of room fails, and then every original stays.
            return long.MaxValue;
        }
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
}
