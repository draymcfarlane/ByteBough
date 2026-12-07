namespace ByteBough.Core.Drives;

public static class DriveUsage
{
    /// <summary>True at 80% used or more: the Home screen's drive bar turns amber.</summary>
    public static bool IsNearlyFull(long usedBytes, long totalBytes) =>
        totalBytes > 0 && usedBytes * 5 >= totalBytes * 4; // whole numbers: used/total >= 4/5
}
