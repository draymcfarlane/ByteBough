using ByteBough.Core.Scanning;

namespace ByteBough.Core.Explorer;

/// <summary>
/// The flat list of rows Explorer's tree shows: a row per visible item, indented by depth.
/// Expanding a folder inserts its children (largest first) right after it; collapsing removes every row below it.
/// A flat list is what lets the UI use a virtualized list, which only draws the rows on screen.
/// A folder shows at most <c>maxChildRows</c> children; the rest are summed up in one "+ N smaller items" row.
/// </summary>
public sealed class TreeRows
{
    private readonly List<TreeRow> _rows = [];
    private readonly int _maxChildRows;

    /// <summary>Starts with <paramref name="root"/> expanded.</summary>
    public TreeRows(ScanNode root, int maxChildRows = 500)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxChildRows);
        _maxChildRows = maxChildRows;
        _rows.Add(new TreeRow(root, 0, IsExpanded: true));
        _rows.AddRange(ChildRows(root, 1));
    }

    public IReadOnlyList<TreeRow> Rows => _rows;

    /// <summary>Expands or collapses the folder at <paramref name="index"/>. Files and the summary row don't change.</summary>
    public RowChange Toggle(int index)
    {
        var row = _rows[index];
        if (row.Node is not { IsFolder: true } node)
        {
            return new RowChange(index + 1, 0, 0);
        }

        if (row.IsExpanded)
        {
            int end = index + 1;
            while (end < _rows.Count && _rows[end].Depth > row.Depth)
            {
                end++;
            }

            int removed = end - (index + 1);
            _rows.RemoveRange(index + 1, removed);
            _rows[index] = row with { IsExpanded = false };
            return new RowChange(index + 1, removed, 0);
        }

        var children = ChildRows(node, row.Depth + 1);
        _rows.InsertRange(index + 1, children);
        _rows[index] = row with { IsExpanded = true };
        return new RowChange(index + 1, 0, children.Count);
    }

    /// <summary>
    /// Expands every folder above <paramref name="node"/> so its row is visible. The rows this adds are one block.
    /// A node hidden behind a "+ N smaller items" row stays hidden (<see cref="IndexOf"/> returns -1).
    /// </summary>
    public RowChange Reveal(ScanNode node)
    {
        var ancestors = new List<ScanNode>();
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            ancestors.Add(parent);
        }

        ancestors.Reverse(); // top down

        int first = -1;
        int inserted = 0;
        foreach (var ancestor in ancestors)
        {
            int index = IndexOf(ancestor);
            if (index < 0)
            {
                break; // not in this tree, or behind a summary row
            }

            if (!_rows[index].IsExpanded)
            {
                var change = Toggle(index);
                if (first < 0)
                {
                    first = change.Index;
                }

                inserted += change.Inserted;
            }
        }

        return first < 0 ? new RowChange(Math.Max(0, IndexOf(node)), 0, 0) : new RowChange(first, 0, inserted);
    }

    /// <summary>The row showing <paramref name="node"/>, or -1 if it isn't visible.</summary>
    public int IndexOf(ScanNode node) => _rows.FindIndex(r => ReferenceEquals(r.Node, node));

    private List<TreeRow> ChildRows(ScanNode folder, int depth)
    {
        // OrderByDescending reads each size once, so a scan still adding sizes can't upset the sort.
        var sorted = folder.Children
            .OrderByDescending(c => c.SizeOnDisk)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var rows = sorted.Take(_maxChildRows).Select(c => new TreeRow(c, depth, IsExpanded: false)).ToList();
        if (sorted.Count > _maxChildRows)
        {
            var hidden = sorted.Skip(_maxChildRows).ToList();
            rows.Add(new TreeRow(null, depth, IsExpanded: false, hidden.Count, hidden.Sum(c => c.SizeOnDisk)));
        }

        return rows;
    }
}
