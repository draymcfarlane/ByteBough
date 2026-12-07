using System.Text.RegularExpressions;
using ByteBough.Windows.Updates;

namespace ByteBough.Windows.Tests.Updates;

public partial class InstalledCopyTests
{
    [Fact]
    public void Uninstall_key_uses_the_installers_AppId()
    {
        var iss = File.ReadAllText(Path.Combine(RepoRoot(), "installer", "ByteBough.iss"));
        var appId = AppIdLine().Match(iss);

        Assert.True(appId.Success, "ByteBough.iss should set AppId");
        Assert.Equal(InstalledCopy.UninstallKeyName, appId.Groups[1].Value + "_is1");
    }

    [Fact]
    public void Reading_install_locations_does_not_throw()
    {
        var (perUser, allUsers) = InstalledCopy.ReadInstallLocations();

        // Either may be missing; when present it's a folder path.
        Assert.True(perUser is null || Path.IsPathRooted(perUser));
        Assert.True(allUsers is null || Path.IsPathRooted(allUsers));
    }

    [Fact]
    public void A_test_run_is_not_an_installed_copy()
    {
        Assert.Equal(Core.Updates.InstallKind.NotInstalled, InstalledCopy.Detect());
    }

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "ByteBough.sln")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("ByteBough.sln not found above the test folder.");
    }

    // AppId={{BD4B1E43-...}  (Inno writes "{{" for a literal "{").
    [GeneratedRegex(@"^AppId=\{(\{[0-9A-Fa-f-]{36}\})", RegexOptions.Multiline)]
    private static partial Regex AppIdLine();
}
