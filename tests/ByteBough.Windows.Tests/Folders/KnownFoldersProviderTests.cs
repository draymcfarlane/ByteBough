using ByteBough.Windows.Folders;

namespace ByteBough.Windows.Tests.Folders;

// Read-only: asks Windows where its folders are.
public class KnownFoldersProviderTests
{
    [Fact]
    public void Known_folders_exist()
    {
        var folders = new KnownFoldersProvider().Get();

        Assert.Equal(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), folders.SystemDrive);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.Windows), folders.Windows, ignoreCase: true);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), folders.UserProfile, ignoreCase: true);
        foreach (var folder in new[]
        {
            folders.Windows, folders.ProgramFiles, folders.ProgramFilesX86, folders.ProgramData, folders.UserProfile,
            folders.RoamingAppData, folders.LocalAppData, folders.LocalLowAppData, folders.Downloads,
        })
        {
            Assert.True(Directory.Exists(folder), "a known folder is missing");
            Assert.False(folder.EndsWith(Path.DirectorySeparatorChar));
        }

        Assert.NotEqual(folders.ProgramFiles, folders.ProgramFilesX86, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Provider_returns_desktop_and_documents()
    {
        var folders = new KnownFoldersProvider().Get();

        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), folders.Desktop, ignoreCase: true);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), folders.Documents, ignoreCase: true);
        foreach (var folder in new[] { folders.Desktop, folders.Documents, folders.Pictures, folders.Music, folders.Videos })
        {
            Assert.True(Path.IsPathFullyQualified(folder), "a user folder isn't a full path");
            Assert.False(folder.EndsWith(Path.DirectorySeparatorChar));
        }
    }
}
