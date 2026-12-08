using ByteBough.Core.Scanning;

namespace ByteBough.Core.Tests.Scanning;

public class FastScanWordingTests
{
    [Fact]
    public void Fast_scan_wording()
    {
        Assert.Equal("Reading C:'s file index…", FastScanWording.PreparingFor(@"C:\"));
        Assert.Equal("Reading D:'s file index…", FastScanWording.PreparingFor(@"d:\"));

        Assert.Equal("Fast scan needs admin permission, so this is a standard scan.", FastScanWording.Declined);
        Assert.Equal("This drive can't be fast-scanned (it isn't NTFS), so this is a standard scan.", FastScanWording.NotSupported);
        Assert.Equal("Network folders use the standard scan.", FastScanWording.NetworkFolder);
        Assert.Equal("Fast scan didn't work this time, so this is a standard scan.", FastScanWording.Failed);

        // What the helper's answer says about the scan: nothing when the index came back.
        Assert.Null(FastScanWording.NoteFor(DriveIndexStatus.Ok));
        Assert.Equal(FastScanWording.Declined, FastScanWording.NoteFor(DriveIndexStatus.AccessDenied));
        Assert.Equal(FastScanWording.NotSupported, FastScanWording.NoteFor(DriveIndexStatus.NotSupported));
        Assert.Equal(FastScanWording.Failed, FastScanWording.NoteFor(DriveIndexStatus.Failed));
    }
}
