using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Scans;

/// <summary>
/// Labels a whole tree after the fact, the way the walker labels it during a scan: each node after its
/// parent, and every folder above a System item marked as containing one. Used for reopened scans, whose
/// saved files hold no labels, so labels always follow today's rules and installed apps.
/// </summary>
public static class TreeLabeler
{
    public static void Apply(ScanNode root, ILabeler labeler)
    {
        // Depth-first with our own stack: a node is taken before any of its children are even queued,
        // so its parent is always labeled first and its old "contains System" mark is cleared before
        // anything below it can set it again.
        var pending = new Stack<ScanNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            node.ClearContainsSystem();
            node.Label = node switch
            {
                { Kind: NodeKind.UnreadableSpace } => DirectoryWalker.UnreadableSpaceLabelFor(skippedFolders: node.Parent?.HoldsNotScanned == true),
                { NotScanned: true } => DirectoryWalker.NotScannedLabel,
                _ => labeler.LabelFor(node),
            };
            if (node.Label.Kind == LabelKind.System || node.Label.Protected)
            {
                node.MarkAncestorsContainSystem();
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }
    }
}
