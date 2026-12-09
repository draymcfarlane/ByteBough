using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;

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
        var (files, folders) = CountsOf(node);
        parent.AddToSelfAndAncestors(-node.SizeOnDisk, -node.LogicalSize, -files, -folders);
        return true;
    }

    /// <summary>
    /// Moves <paramref name="node"/> into <paramref name="folder"/> as <paramref name="newName"/>, for a move into a
    /// folder the scan also covers: sizes leave the old folders and arrive in the new ones, so the total stays. It's
    /// labeled again where it lands (<paramref name="labeler"/>): a cache moved into a folder of yours is yours there.
    /// Returns the node in its new place, or null when there's nothing to do: the node isn't in the tree (or is the
    /// root), or <paramref name="folder"/> is a file or inside the node itself.
    /// </summary>
    public static ScanNode? MoveInto(ScanNode node, ScanNode folder, string newName, ILabeler labeler)
    {
        if (!folder.IsFolder)
        {
            return null;
        }

        for (var above = folder; above is not null; above = above.Parent)
        {
            if (ReferenceEquals(above, node))
            {
                return null;
            }
        }

        if (!Remove(node))
        {
            return null;
        }

        // A node's name and parent never change, so the node is copied into its new place.
        var moved = CopyInto(node, folder, newName);
        folder.PublishChildren([.. folder.Children, moved]);
        var (files, folders) = CountsOf(node);
        folder.AddToSelfAndAncestors(node.SizeOnDisk, node.LogicalSize, files, folders);
        TreeLabeler.Apply(moved, labeler);
        return moved;
    }

    /// <summary>The node at <paramref name="path"/> (any case, trailing backslash or not), or null if the scan has none.</summary>
    public static ScanNode? Find(ScanNode root, string path)
    {
        if (!WinPath.IsSameOrUnder(path, root.FullPath))
        {
            return null;
        }

        var node = root;
        var rest = path.TrimEnd(WinPath.Separator)[root.FullPath.TrimEnd(WinPath.Separator).Length..];
        foreach (var name in rest.Split(WinPath.Separator, StringSplitOptions.RemoveEmptyEntries))
        {
            node = node.Children.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
            if (node is null)
            {
                return null;
            }
        }

        return node;
    }

    private static ScanNode CopyInto(ScanNode node, ScanNode parent, string name)
    {
        var copy = new ScanNode(name, parent, node.Kind, node.Attributes, node.LastWriteUtc, node.LastAccessUtc)
        {
            Label = node.Label,
            CouldNotRead = node.CouldNotRead,
        };
        copy.SetOwnSize(node.SizeOnDisk, node.LogicalSize);
        copy.SetCounts(node.FileCount, node.FolderCount);
        copy.PublishChildren([.. node.Children.Select(child => CopyInto(child, copy, child.Name))]);
        return copy;
    }

    // A folder's counts are what's below it, so the folder itself is one more folder.
    private static (long Files, long Folders) CountsOf(ScanNode node) => (
        node.Kind switch
        {
            NodeKind.Folder => node.FileCount,
            NodeKind.File => 1,
            _ => 0,
        },
        node.IsFolder ? node.FolderCount + 1 : 0);
}
