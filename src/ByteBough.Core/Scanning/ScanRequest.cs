namespace ByteBough.Core.Scanning;

/// <summary>What to scan.</summary>
/// <param name="RootPath">A drive root ("C:\") or a folder.</param>
/// <param name="ExpectedBytes">For whole-drive scans, the drive's used space; drives the progress bar
/// and the "Space ByteBough couldn't read" row. Null for folder scans.</param>
/// <param name="MaxParallelism">How many folders to read at once (lower for hard disks).</param>
public sealed record ScanRequest(string RootPath, long? ExpectedBytes, int MaxParallelism = 8);
