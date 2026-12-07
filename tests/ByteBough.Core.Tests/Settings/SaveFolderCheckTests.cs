using ByteBough.Core.Settings;

namespace ByteBough.Core.Tests.Settings;

public class SaveFolderCheckTests
{
    private static readonly string[] OneDrive = [@"C:\Users\you\OneDrive"];

    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\server\share\Scans")]
    [InlineData(@"\\?\UNC\server\share\Scans")]
    public void Unc_path_is_a_network_folder(string folder)
    {
        Assert.Equal(SaveFolderProblem.NetworkFolder, SaveFolderCheck.Check(folder, OneDrive, isNetworkDrive: false));
    }

    [Fact]
    public void Mapped_network_drive_is_a_network_folder()
    {
        Assert.Equal(SaveFolderProblem.NetworkFolder, SaveFolderCheck.Check(@"Z:\Scans", OneDrive, isNetworkDrive: true));
    }

    [Theory]
    [InlineData(@"C:\Users\you\OneDrive\Scans")]
    [InlineData(@"c:\users\YOU\onedrive\scans")]
    [InlineData(@"C:\Users\you\OneDrive")]
    [InlineData(@"C:\Users\you\OneDrive\")]
    public void Folder_inside_OneDrive_is_cloud_synced(string folder)
    {
        Assert.Equal(SaveFolderProblem.CloudSynced, SaveFolderCheck.Check(folder, OneDrive, isNetworkDrive: false));
    }

    [Theory]
    [InlineData(@"D:\Scans")]
    [InlineData(@"C:\Users\you\OneDriveBackup")]
    [InlineData(@"C:\Users\you\AppData\Local\ByteBough\scans")]
    public void Local_folder_has_no_problem(string folder)
    {
        Assert.Equal(SaveFolderProblem.None, SaveFolderCheck.Check(folder, OneDrive, isNetworkDrive: false));
    }

    [Fact]
    public void Blank_cloud_roots_are_ignored()
    {
        Assert.Equal(SaveFolderProblem.None, SaveFolderCheck.Check(@"D:\Scans", ["", "  "], isNetworkDrive: false));
    }
}
