using ByteBough.Windows.Apps;

namespace ByteBough.Windows.Tests.Apps;

// Read-only: lists this PC's installed apps without changing anything or printing them.
public class RegistryInstalledAppsProviderTests
{
    [Fact]
    public void Installed_apps_are_read()
    {
        var apps = new RegistryInstalledAppsProvider().GetInstalledApps();

        Assert.NotEmpty(apps);
        Assert.All(apps, app => Assert.False(string.IsNullOrWhiteSpace(app.Name)));
        Assert.All(apps.Where(a => a.InstallFolder is not null), app =>
        {
            Assert.True(Path.IsPathFullyQualified(app.InstallFolder!));
            Assert.False(app.InstallFolder!.EndsWith(Path.DirectorySeparatorChar) && app.InstallFolder.Length > 3);
        });
    }
}
