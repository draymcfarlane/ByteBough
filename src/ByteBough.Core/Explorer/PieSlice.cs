using ByteBough.Core.Scanning;

namespace ByteBough.Core.Explorer;

/// <summary>One slice of Explorer's donut. <paramref name="Node"/> is null for "Other".</summary>
public sealed record PieSlice(string Name, long Size, ScanNode? Node);
