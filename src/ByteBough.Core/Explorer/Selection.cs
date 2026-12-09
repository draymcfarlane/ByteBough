using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Explorer;

/// <summary>
/// The items ticked in Explorer. A ticked folder covers everything inside it, so nothing is counted twice:
/// ticking a folder absorbs any ticked items inside it, and ticking an item inside a ticked folder changes nothing.
/// </summary>
public sealed class Selection
{
    private readonly HashSet<ScanNode> _selected = new(ReferenceEqualityComparer.Instance);

    /// <summary>How many items are ticked (a folder counts once).</summary>
    public int Count => _selected.Count;

    /// <summary>Size on disk of everything ticked.</summary>
    public long TotalSize => _selected.Sum(n => n.SizeOnDisk);

    /// <summary>The ticked items (a ticked folder, not what's inside it).</summary>
    public IReadOnlyList<ScanNode> Nodes => [.. _selected];

    /// <summary>
    /// False for System items, folders holding System items (such as C:\), folders ByteBough couldn't read
    /// and the "Space ByteBough couldn't read" row. Safety rule 3: these can't be ticked anywhere. Also false for
    /// folders the user chose never to scan and the folders holding them: what's inside them is unknown.
    /// </summary>
    public static bool CanSelect(ScanNode node) =>
        node.Kind != NodeKind.UnreadableSpace
        && node.Label.Kind != LabelKind.System
        && node.Label.Selectable
        && !node.ContainsSystem
        && !node.CouldNotRead
        && !node.NotScanned
        && !node.HoldsNotScanned
        && !node.HoldsUnreadable;

    /// <summary>Ticks <paramref name="node"/>. False if it can't be selected.</summary>
    public bool TryAdd(ScanNode node)
    {
        if (!CanSelect(node))
        {
            return false;
        }

        if (IsSelected(node))
        {
            return true; // already covered by a ticked folder
        }

        _selected.RemoveWhere(selected => IsInside(selected, node));
        _selected.Add(node);
        return true;
    }

    /// <summary>Unticks <paramref name="node"/>. An item covered by a ticked folder stays covered.</summary>
    public void Remove(ScanNode node) => _selected.Remove(node);

    public void Clear() => _selected.Clear();

    /// <summary>
    /// Unticks items that can no longer be selected: while a scan runs, a ticked folder can turn out to hold
    /// a System item, or turn out unreadable, after it was ticked. Returns how many were unticked.
    /// </summary>
    public int RemoveUnselectable() => _selected.RemoveWhere(node => !CanSelect(node));

    /// <summary>True if <paramref name="node"/> or a folder above it is ticked.</summary>
    public bool IsSelected(ScanNode node)
    {
        for (var current = node; current is not null; current = current.Parent)
        {
            if (_selected.Contains(current))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInside(ScanNode node, ScanNode folder)
    {
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (ReferenceEquals(parent, folder))
            {
                return true;
            }
        }

        return false;
    }
}
