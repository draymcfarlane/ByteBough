using ByteBough.Core.Scanning;

namespace ByteBough.Core.Cleanup;

/// <summary>Updates a scan after a clean-up, so Explorer and the saved results are right without a new scan.</summary>
public static class TreeUpdate
{
    /// <summary>
    /// Takes <paramref name="node"/> out of its folder and subtracts its size and counts from every folder above it.
    /// False when there's nothing to do: it's the scan's root, or it was already removed.
    /// </summary>
    public static bool Remove(ScanNode node)
    {
        if (node.Parent is not { } parent)
        {
            return false;
        }

        var children = parent.Children;
        var index = -1;
        for (var i = 0; i < children.Count; i++)
        {
            if (ReferenceEquals(children[i], node))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return false;
        }

        var remaining = new ScanNode[children.Count - 1];
        for (int i = 0, j = 0; i < children.Count; i++)
        {
            if (i != index)
            {
                remaining[j++] = children[i];
            }
        }

        parent.PublishChildren(remaining);

        // A folder's counts are what's below it, so the folder itself is one more folder.
        var files = node.Kind switch
        {
            NodeKind.Folder => node.FileCount,
            NodeKind.File => 1,
            _ => 0,
        };
        var folders = node.IsFolder ? node.FolderCount + 1 : 0;
        parent.AddToSelfAndAncestors(-node.SizeOnDisk, -node.LogicalSize, -files, -folders);
        return true;
    }
}
