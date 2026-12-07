using ByteBough.Core.Drives;

namespace ByteBough.Core.Tests.Drives;

public class DriveUsageTests
{
    private const long GB = 1024L * 1024 * 1024;

    [Theory]
    [InlineData(412 * GB, 476 * GB, true)]
    [InlineData(1382 * GB, 1863 * GB, false)]   // 1.35 TB of 1.82 TB
    [InlineData(80 * GB, 100 * GB, true)]       // exactly 80%
    [InlineData(79 * GB, 100 * GB, false)]
    [InlineData(0, 0, false)]                   // no size reported
    public void IsNearlyFull_at_80_percent_or_more(long used, long total, bool expected)
    {
        Assert.Equal(expected, DriveUsage.IsNearlyFull(used, total));
    }

    [Fact]
    public void UsedBytes_is_total_minus_free()
    {
        Assert.Equal(412 * GB, new DriveSummary(@"C:\", "Windows", "SSD", true, 476 * GB, 64 * GB).UsedBytes);
    }

    [Theory]
    [InlineData(DriveMedia.NvmeSsd, true, "NVMe SSD · system drive")]
    [InlineData(DriveMedia.Ssd, false, "SSD")]
    [InlineData(DriveMedia.Hdd, false, "HDD")]
    [InlineData(DriveMedia.Usb, false, "USB drive")]
    [InlineData(DriveMedia.SdCard, false, "SD card")]
    [InlineData(null, true, "System drive")]
    [InlineData(null, false, "")]
    public void Description_reads_like_the_design(DriveMedia? media, bool isSystemDrive, string expected)
    {
        Assert.Equal(expected, DriveDescription.Describe(media, isSystemDrive));
    }
}
