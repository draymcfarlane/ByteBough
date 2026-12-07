using ByteBough.Core.Labels;

namespace ByteBough.Core.Apps;

/// <summary>Lists the apps in Windows' "Installed apps" (the registry's Uninstall keys).</summary>
public interface IInstalledAppsProvider
{
    IReadOnlyList<InstalledApp> GetInstalledApps();
}
