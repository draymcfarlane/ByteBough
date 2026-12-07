using ByteBough.Core.Scanning;

namespace ByteBough.Core.Explorer;

/// <summary>Splits a folder into donut slices: its biggest children, largest first, and "Other" for the rest.</summary>
public static class PieSlices
{
    public const string OtherName = "Other";

    /// <summary>
    /// All children when there are at most <paramref name="maxSlices"/>; otherwise the largest
    /// <c>maxSlices − 1</c> plus "Other". Children of size 0 are left out. A file has no slices.
    /// </summary>
    public static IReadOnlyList<PieSlice> For(ScanNode folder, int maxSlices = 5)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSlices, 2);

        // Read each size once: a running scan can still be adding to them.
        var children = folder.Children
            .Select(c => (Node: c, Size: c.SizeOnDisk))
            .Where(c => c.Size > 0)
            .OrderByDescending(c => c.Size)
            .ThenBy(c => c.Node.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (children.Count <= maxSlices)
        {
            return children.Select(c => new PieSlice(c.Node.Name, c.Size, c.Node)).ToList();
        }

        var slices = children.Take(maxSlices - 1).Select(c => new PieSlice(c.Node.Name, c.Size, c.Node)).ToList();
        slices.Add(new PieSlice(OtherName, children.Skip(maxSlices - 1).Sum(c => c.Size), null));
        return slices;
    }
}
