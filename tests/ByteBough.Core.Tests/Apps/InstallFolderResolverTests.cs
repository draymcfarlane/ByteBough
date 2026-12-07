using ByteBough.Core.Apps;

namespace ByteBough.Core.Tests.Apps;

public class InstallFolderResolverTests
{
    [Theory]
    [InlineData(@"C:\Program Files\Xyz\", @"C:\Program Files\Xyz")]
    [InlineData(@"C:\Program Files\Xyz", @"C:\Program Files\Xyz")]
    [InlineData(@"""C:\Program Files\Xyz""", @"C:\Program Files\Xyz")]
    [InlineData(@"  C:\Program Files\Xyz  ", @"C:\Program Files\Xyz")]
    public void InstallLocation_is_used_and_tidied(string installLocation, string expected)
    {
        Assert.Equal(expected, InstallFolderResolver.Resolve(installLocation, displayIcon: null, uninstallString: null));
    }

    [Theory]
    [InlineData(@"""C:\Program Files\Xyz\xyz.exe"",0", @"C:\Program Files\Xyz")]
    [InlineData(@"C:\Program Files\Xyz\xyz.exe", @"C:\Program Files\Xyz")]
    [InlineData(@"C:\Program Files\Xyz\app.ico,-101", @"C:\Program Files\Xyz")]
    public void Empty_location_falls_back_to_the_icon_folder(string displayIcon, string expected)
    {
        Assert.Equal(expected, InstallFolderResolver.Resolve("", displayIcon, uninstallString: null));
    }

    [Theory]
    [InlineData(@"C:\Windows\Installer\{1234-5678}\icon.exe,0")]
    [InlineData(@"C:\WINDOWS\system32\msiexec.exe,0")]
    [InlineData(@"C:\ProgramData\Package Cache\{1234-5678}\setup.exe,0")]
    [InlineData(@"xyz.exe,0")]
    public void Icon_in_a_shared_Windows_or_installer_folder_gives_null(string displayIcon)
    {
        Assert.Null(InstallFolderResolver.Resolve(null, displayIcon, uninstallString: null));
    }

    [Fact]
    public void MsiExec_uninstall_string_gives_null()
    {
        Assert.Null(InstallFolderResolver.Resolve(null, null, "MsiExec.exe /X{12345678-1234-1234-1234-123456789012}"));
    }

    [Theory]
    [InlineData(@"""C:\Program Files\Xyz\uninst.exe"" /S", @"C:\Program Files\Xyz")]
    [InlineData(@"C:\Program Files\Xyz\uninstall.exe", @"C:\Program Files\Xyz")]
    public void Uninstaller_folder_is_the_last_resort(string uninstallString, string expected)
    {
        Assert.Equal(expected, InstallFolderResolver.Resolve(null, null, uninstallString));
    }

    [Fact]
    public void Nothing_known_gives_null()
    {
        Assert.Null(InstallFolderResolver.Resolve(null, null, null));
        Assert.Null(InstallFolderResolver.Resolve(" ", "", ""));
    }
}
