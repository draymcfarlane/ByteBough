namespace ByteBough.Core.Scanning;

/// <summary>The Scanning screen's "Biggest so far" list.</summary>
public static class BiggestItems
{
    /// <summary>
    /// The <paramref name="count"/> biggest items, looking past folders where one child holds most of the size:
    /// a scan of C:\ lists C:\Users\you\Downloads rather than C:\Users. A folder and its own child are never
    /// both listed, and "Space ByteBough couldn't read" never is. Safe to call while the scan is still running.
    /// </summary>
    public static IReadOnlyList<ScanNode> Find(ScanNode root, int count = 5)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        var items = Listable(root.Children).ToList();
        while (true)
        {
            // OrderByDescending reads each size once, so sizes growing mid-sort can't upset it.
            var top = items.OrderByDescending(n => n.SizeOnDisk).Take(count).ToList();
            var dominated = top.FirstOrDefault(HasDominantChild);
            if (dominated is null)
            {
                return top;
            }

            items.Remove(dominated);
            items.AddRange(Listable(dominated.Children));
        }
    }

    /// <summary>A folder with one child holding more than half its size.</summary>
    private static bool HasDominantChild(ScanNode node)
    {
        if (!node.IsFolder)
        {
            return false;
        }

        long size = node.SizeOnDisk;
        return node.Children.Any(c => c.SizeOnDisk > size / 2.0);
    }

    private static IEnumerable<ScanNode> Listable(IEnumerable<ScanNode> nodes) =>
        nodes.Where(n => n.Kind != NodeKind.UnreadableSpace);
}
