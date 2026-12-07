namespace ByteBough.Core.Drives;

/// <summary>One drive on the Home screen: "C:", "Windows", "NVMe SSD · system drive", its size and free space.</summary>
public sealed record DriveSummary(string Root, string Name, string Description, bool IsSystemDrive, long TotalBytes, long FreeBytes)
{
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
}
