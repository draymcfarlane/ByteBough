using ByteBough.Core.Drives;
using ByteBough.Core.Paths;

namespace ByteBough.Core.Scanning;

/// <summary>What to scan.</summary>
/// <param name="RootPath">A drive root ("C:\") or a folder.</param>
/// <param name="ExpectedBytes">For whole-drive scans, the drive's used space; drives the progress bar
/// and the "Space ByteBough couldn't read" row. Null for folder scans.</param>
/// <param name="MaxParallelism">How many folders to read at once (lower for hard disks).</param>
public sealed record ScanRequest(string RootPath, long? ExpectedBytes, int MaxParallelism = 8)
{
    /// <summary>
    /// Folders below the root that are listed but never read ("Never scan these folders" in Settings). Matched
    /// ignoring case and a trailing backslash; the root itself is always read.
    /// </summary>
    public IReadOnlyList<string> NeverScan { get; init; } = [];

    private const int HardDiskParallelism = 2; // a spinning disk slows down when asked for many folders at once
    private const int DefaultParallelism = 8;

    /// <summary>
    /// The request for scanning <paramref name="path"/> on <paramref name="drive"/> (null for a network folder).
    /// A whole-drive scan expects the drive's used space, which drives the progress bar.
    /// </summary>
    public static ScanRequest For(string path, DriveSummary? drive)
    {
        long? expected = drive is not null && WinPath.IsDriveRoot(path) ? drive.UsedBytes : null;
        int parallelism = drive?.Media == DriveMedia.Hdd ? HardDiskParallelism : DefaultParallelism;
        return new ScanRequest(path, expected, parallelism);
    }
}
