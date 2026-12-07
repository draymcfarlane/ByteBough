using System.Security;
using ByteBough.Core.Apps;
using ByteBough.Core.Labels;
using Microsoft.Win32;

namespace ByteBough.Windows.Apps;

/// <summary>
/// Reads the apps listed in Windows' "Installed apps" from the registry's Uninstall keys:
/// 64-bit and 32-bit apps for every account (HKLM), and apps installed just for you (HKCU). Read-only.
/// </summary>
public sealed class RegistryInstalledAppsProvider : IInstalledAppsProvider
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private static readonly (RegistryHive Hive, RegistryView View)[] Locations =
    [
        (RegistryHive.LocalMachine, RegistryView.Registry64),
        (RegistryHive.LocalMachine, RegistryView.Registry32), // HKLM\SOFTWARE\WOW6432Node
        (RegistryHive.CurrentUser, RegistryView.Default),
    ];

    public IReadOnlyList<InstalledApp> GetInstalledApps()
    {
        var apps = new List<InstalledApp>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (hive, view) in Locations)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = root.OpenSubKey(UninstallKey);
                if (uninstall is null)
                {
                    continue;
                }

                foreach (var entryName in uninstall.GetSubKeyNames())
                {
                    try
                    {
                        using var entry = uninstall.OpenSubKey(entryName);
                        if (entry is not null && ReadApp(entry) is { } app && seen.Add($"{app.Name}|{app.InstallFolder}"))
                        {
                            apps.Add(app);
                        }
                    }
                    catch (Exception e) when (e is SecurityException or IOException or UnauthorizedAccessException)
                    {
                        // One unreadable entry doesn't stop the list.
                    }
                }
            }
            catch (Exception e) when (e is SecurityException or IOException or UnauthorizedAccessException)
            {
                // A whole location we can't read: use the others.
            }
        }

        return apps;
    }

    private static InstalledApp? ReadApp(RegistryKey entry)
    {
        var name = (entry.GetValue("DisplayName") as string)?.Trim();
        if (string.IsNullOrEmpty(name)
            || entry.GetValue("SystemComponent") is 1           // hidden from Installed apps
            || entry.GetValue("ParentKeyName") is string         // an update to another entry
            || entry.GetValue("ReleaseType") is "Update" or "Hotfix" or "Security Update" or "Service Pack")
        {
            return null;
        }

        var publisher = (entry.GetValue("Publisher") as string)?.Trim();
        var folder = InstallFolderResolver.Resolve(
            Expand(entry.GetValue("InstallLocation")),
            Expand(entry.GetValue("DisplayIcon")),
            Expand(entry.GetValue("UninstallString")));

        return new InstalledApp(name, string.IsNullOrEmpty(publisher) ? null : publisher, folder);
    }

    /// <summary>Some installers write %ProgramFiles% into plain text values.</summary>
    private static string? Expand(object? value) => value is string text ? Environment.ExpandEnvironmentVariables(text) : null;
}
