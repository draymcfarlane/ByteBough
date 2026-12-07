using ByteBough.Core.Updates;

namespace ByteBough.Core.Tests.Updates;

public class UpdateInstallTests
{
    private const string PerUserFolder = @"C:\Users\you\AppData\Local\Programs\ByteBough";
    private const string AllUsersFolder = @"C:\Program Files\ByteBough";

    [Fact]
    public void Per_user_install_updates_for_the_current_user()
    {
        Assert.Equal(InstallKind.PerUser, UpdateInstall.Detect(PerUserFolder, PerUserFolder + @"\", allUsersLocation: null));
    }

    [Fact]
    public void All_users_install_updates_for_everyone()
    {
        Assert.Equal(InstallKind.AllUsers, UpdateInstall.Detect(AllUsersFolder, perUserLocation: null, AllUsersFolder + @"\"));
        Assert.Equal(InstallKind.AllUsers, UpdateInstall.Detect(@"D:\Apps\ByteBough", PerUserFolder, @"D:\Apps\ByteBough\"));
    }

    [Fact]
    public void A_copy_Setup_did_not_install_cannot_update_itself()
    {
        Assert.Equal(InstallKind.NotInstalled, UpdateInstall.Detect(@"C:\Users\you\Downloads\ByteBough", PerUserFolder, AllUsersFolder));
        Assert.Equal(InstallKind.NotInstalled, UpdateInstall.Detect(PerUserFolder + @"\old", PerUserFolder, null));
        Assert.Equal(InstallKind.NotInstalled, UpdateInstall.Detect(PerUserFolder, null, null));
    }

    [Fact]
    public void Matching_ignores_case_and_trailing_backslashes()
    {
        Assert.Equal(InstallKind.PerUser, UpdateInstall.Detect(@"c:\users\YOU\appdata\local\programs\bytebough\", PerUserFolder, null));
    }

    [Fact]
    public void Arguments_are_silent_and_relaunch()
    {
        const string log = @"C:\Users\you\AppData\Local\Temp\ByteBough-Update\setup.log";

        Assert.Equal(
            "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RELAUNCH=1 /CURRENTUSER /LOG=\"" + log + "\"",
            UpdateInstall.Arguments(InstallKind.PerUser, log));
        Assert.Contains(" /ALLUSERS ", UpdateInstall.Arguments(InstallKind.AllUsers, log));
        Assert.Throws<ArgumentException>(() => UpdateInstall.Arguments(InstallKind.NotInstalled, log));
    }
}
