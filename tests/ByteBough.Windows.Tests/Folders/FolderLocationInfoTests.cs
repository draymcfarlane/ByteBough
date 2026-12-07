using ByteBough.Windows.Folders;

namespace ByteBough.Windows.Tests.Folders;

// Read-only: looks at paths and environment variables, touches no files.
public class FolderLocationInfoTests
{
    [Fact]
    public void Unc_path_is_a_network_drive()
    {
        Assert.True(new FolderLocationInfo().IsNetworkDrive(@"\\server\share\Scans"));
    }

    [Fact]
    public void Temp_folder_is_not_a_network_drive()
    {
        Assert.False(new FolderLocationInfo().IsNetworkDrive(Path.GetTempPath()));
    }

    [Fact]
    public void Cloud_roots_are_the_OneDrive_folders_that_are_set()
    {
        var expected = new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }
            .Select(Environment.GetEnvironmentVariable)
            .OfType<string>()
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(expected, new FolderLocationInfo().CloudRoots());
    }
}
