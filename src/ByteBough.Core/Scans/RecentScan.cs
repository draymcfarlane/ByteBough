namespace ByteBough.Core.Scans;

/// <summary>
/// One line in Home's "Recent scans". <see cref="ResultFile"/> points at saved results; <see cref="Partial"/> is a scan
/// that was cancelled before it read everything.
/// </summary>
public sealed record RecentScan(string Path, DateTime ScannedUtc, long SizeOnDisk, long Files, string? ResultFile = null, bool Partial = false);
