using ByteBough.Core.Scanning;

namespace ByteBough.Core.Explorer;

/// <summary>
/// One visible row of Explorer's tree. <paramref name="Node"/> is null for the "+ N smaller items" row
/// that stands in for the children past the row limit (<paramref name="HiddenCount"/> items, <paramref name="HiddenSize"/> bytes).
/// </summary>
public sealed record TreeRow(ScanNode? Node, int Depth, bool IsExpanded, int HiddenCount = 0, long HiddenSize = 0);

/// <summary>What a toggle did to the row list: at <paramref name="Index"/>, removed then inserted that many rows.</summary>
public readonly record struct RowChange(int Index, int Removed, int Inserted);
