using ByteBough.Windows.Drives;

namespace ByteBough.Windows.Tests.Drives;

// Read-only: lists drives and their sizes.
public class DriveProviderTests
{
    [Fact]
    public void System_drive_is_listed_and_marked()
    {
        var drives = new DriveProvider().GetDrives();

        var system = Assert.Single(drives, d => d.IsSystemDrive);
        Assert.Equal(Path.GetPathRoot(Environment.SystemDirectory), system.Root, ignoreCase: true);
        Assert.True(system.TotalBytes > 0);
        Assert.True(system.UsedBytes > 0);
        Assert.EndsWith("system drive", system.Description, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(system.Name));
    }

    [Fact]
    public void Drives_are_in_letter_order()
    {
        var roots = new DriveProvider().GetDrives().Select(d => d.Root).ToList();

        Assert.Equal(roots.Order(StringComparer.OrdinalIgnoreCase), roots);
    }
}
