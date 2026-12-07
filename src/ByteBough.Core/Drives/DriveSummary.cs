namespace ByteBough.Core.Drives;

/// <summary>One drive on the Home screen: "C:", "Windows", "NVMe SSD · system drive", its size and free space.</summary>
/// <param name="Media">The kind of storage, if Windows could say (a hard disk is scanned more gently).</param>
public sealed record DriveSummary(string Root, string Name, string Description, bool IsSystemDrive, long TotalBytes, long FreeBytes,
    DriveMedia? Media = null)
{
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
}
