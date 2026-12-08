using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>
/// What's ticked on the Suggestions page, kept apart from Explorer's ticks. Two rows can share a file, or one
/// row's folder can hold another row's file: each is cleaned, and counted, once.
/// </summary>
public sealed class SuggestionTicks
{
    private readonly List<SuggestionItem> _items = [];

    /// <summary>How many rows are ticked.</summary>
    public int Count => _items.Count;

    /// <summary>The ticked rows, in the order they were ticked.</summary>
    public IReadOnlyList<SuggestionItem> Items => [.. _items];

    /// <summary>Everything to clean, each once, leaving out anything inside another ticked folder.</summary>
    public IReadOnlyList<ScanNode> Nodes => SuggestionNodes.TopMost(_items.SelectMany(i => i.Nodes));

    /// <summary>The space the ticked rows take, counting each node once.</summary>
    public long TotalSize => Nodes.Sum(n => n.SizeOnDisk);

    public void Tick(SuggestionItem item)
    {
        if (!IsTicked(item))
        {
            _items.Add(item);
        }
    }

    public void Untick(SuggestionItem item) => _items.RemoveAll(i => ReferenceEquals(i, item));

    public bool IsTicked(SuggestionItem item) => _items.Exists(i => ReferenceEquals(i, item));
}
