using System.Security;
using ByteBough.Core.Updates;
using Microsoft.Win32;

namespace ByteBough.Windows.Updates;

/// <summary>
/// Where Setup installed ByteBough, read from Windows' list of installed apps (the "Uninstall" registry keys).
/// A per-user install is listed under HKEY_CURRENT_USER, an install for everyone under HKEY_LOCAL_MACHINE.
/// </summary>
public static class InstalledCopy
{
    /// <summary>Inno Setup names the key after the installer's AppId plus "_is1".</summary>
    public const string UninstallKeyName = "{BD4B1E43-D865-4201-8F7F-1CA2A0FA24BF}_is1";

    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName;

    /// <summary>How the running copy was installed (its folder compared with Setup's records).</summary>
    public static InstallKind Detect()
    {
        var (perUser, allUsers) = ReadInstallLocations();
        return UpdateInstall.Detect(AppContext.BaseDirectory, perUser, allUsers);
    }

    /// <summary>The folders Setup recorded, or null where there's no install. Only reads the registry.</summary>
    public static (string? PerUser, string? AllUsers) ReadInstallLocations() =>
        (ReadLocation(Registry.CurrentUser), ReadLocation(Registry.LocalMachine));

    private static string? ReadLocation(RegistryKey hive)
    {
        try
        {
            using var key = hive.OpenSubKey(UninstallKey);
            return key?.GetValue("InstallLocation") is string { Length: > 0 } location ? location : null;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }
}
