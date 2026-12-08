using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>Small questions the suggestion finders all ask about nodes.</summary>
internal static class SuggestionNodes
{
    /// <summary>
    /// True for your own files, including ones Suggestions has since labeled Duplicate, Likely version
    /// or Old download, so the next search still finds them.
    /// </summary>
    public static bool IsYourFile(ScanNode node) => (node.Label.Original ?? node.Label).Kind == LabelKind.YourFiles;

    /// <summary>
    /// When an item was last used: for a file, its last-changed date, or its last-opened date if Windows
    /// tracks that and it's later. For a folder, the newest such date of any file inside it.
    /// </summary>
    public static DateTime NewestDate(ScanNode item, bool lastAccessTracked)
    {
        if (!item.IsFolder)
        {
            return FileDate(item, lastAccessTracked);
        }

        // A folder's own last-opened date changes whenever something lists it, the scan included,
        // so only the files inside say when it was last used. An empty folder uses its own date.
        DateTime? newest = null;
        var stack = new Stack<ScanNode>();
        stack.Push(item);
        while (stack.Count > 0)
        {
            foreach (var child in stack.Pop().Children)
            {
                if (child.IsFolder)
                {
                    stack.Push(child);
                }
                else if (child.Kind == NodeKind.File)
                {
                    var date = FileDate(child, lastAccessTracked);
                    newest = newest is null || date > newest ? date : newest;
                }
            }
        }

        return newest ?? item.LastWriteUtc;
    }

    /// <summary>
    /// Each node once, leaving out any that sit inside another one in the list, in the order first seen.
    /// Cleaning these cleans everything in the list exactly once.
    /// </summary>
    public static List<ScanNode> TopMost(IEnumerable<ScanNode> nodes)
    {
        var all = new HashSet<ScanNode>(ReferenceEqualityComparer.Instance);
        var ordered = new List<ScanNode>();
        foreach (var node in nodes)
        {
            if (all.Add(node))
            {
                ordered.Add(node);
            }
        }

        return ordered.Where(node => !HasAncestorIn(node, all)).ToList();
    }

    /// <summary>The space the nodes take, counting each node (and anything inside another) once.</summary>
    public static long SizeOf(IEnumerable<ScanNode> nodes) => TopMost(nodes).Sum(n => n.SizeOnDisk);

    public static bool HasAncestorIn(ScanNode node, IReadOnlySet<ScanNode> set)
    {
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (set.Contains(parent))
            {
                return true;
            }
        }

        return false;
    }

    // Changing a file counts as using it, so a file opened long ago but changed recently isn't old.
    private static DateTime FileDate(ScanNode file, bool lastAccessTracked) =>
        lastAccessTracked && file.LastAccessUtc > file.LastWriteUtc ? file.LastAccessUtc : file.LastWriteUtc;
}
