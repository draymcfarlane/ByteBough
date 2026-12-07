namespace ByteBough.Core.Scans;

/// <summary>One line in Home's "Recent scans". <see cref="ResultFile"/> points at saved results (Task 11).</summary>
public sealed record RecentScan(string Path, DateTime ScannedUtc, long SizeOnDisk, long Files, string? ResultFile = null);
