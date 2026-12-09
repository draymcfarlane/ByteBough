using ByteBough.Windows.Scanning;

namespace ByteBough.Windows.Tests.Scanning;

/// <summary>
/// Fast scan's helper is ByteBough.exe started as admin, so it may only start from a folder that needs admin to change.
/// These read folders' permissions only; nothing is changed.
/// </summary>
public class HelperFolderTests
{
    [Fact]
    public void A_folder_you_can_change_is_not_safe_for_the_helper()
    {
        // Like a "just me" install in %LOCALAPPDATA%\Programs: a program running as you could swap the file.
        using var temp = new TempFolder();
        var exe = temp.File(@"ByteBough\ByteBough.exe", 10);

        Assert.True(HelperFolder.CanBeChangedWithoutAdmin(exe));
        Assert.False(HelperFolder.IsSafe(exe));
    }

    [Fact]
    public void A_folder_only_admins_can_change_is_safe_for_the_helper()
    {
        // Windows' own folder has the same kind of permissions as Program Files.
        var exe = Path.Combine(Environment.SystemDirectory, "cmd.exe");

        Assert.False(HelperFolder.CanBeChangedWithoutAdmin(exe));
        Assert.True(HelperFolder.IsSafe(exe));
    }

    [Fact]
    public void A_file_that_cant_be_checked_is_not_safe_for_the_helper()
    {
        using var temp = new TempFolder();

        Assert.False(HelperFolder.IsSafe(temp.PathOf(@"gone\ByteBough.exe")));
        Assert.False(HelperFolder.IsSafe(null));
    }
}
