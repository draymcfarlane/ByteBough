using ByteBough.Core.Drives;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Tests.Scanning;

public class ScanRequestTests
{
    private static readonly DriveSummary Ssd = new(@"C:\", "Local Disk", "SSD", true, TotalBytes: 100, FreeBytes: 40, DriveMedia.Ssd);

    [Fact]
    public void Whole_drive_scan_expects_the_drive_used_space() =>
        Assert.Equal(60, ScanRequest.For(@"C:\", Ssd).ExpectedBytes);

    [Fact]
    public void Folder_scan_has_no_expected_size() =>
        Assert.Null(ScanRequest.For(@"C:\Users", Ssd).ExpectedBytes);

    [Fact]
    public void Hard_disk_reads_two_folders_at_once() =>
        Assert.Equal(2, ScanRequest.For(@"C:\", Ssd with { Media = DriveMedia.Hdd }).MaxParallelism);

    [Theory]
    [InlineData(DriveMedia.Ssd)]
    [InlineData(DriveMedia.NvmeSsd)]
    [InlineData(null)]
    public void Other_drives_read_eight_folders_at_once(DriveMedia? media) =>
        Assert.Equal(8, ScanRequest.For(@"C:\", Ssd with { Media = media }).MaxParallelism);

    [Fact]
    public void Network_folder_has_no_drive()
    {
        var request = ScanRequest.For(@"\\server\share\photos", drive: null);

        Assert.Equal(@"\\server\share\photos", request.RootPath);
        Assert.Null(request.ExpectedBytes);
        Assert.Equal(8, request.MaxParallelism);
    }
}
