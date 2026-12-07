using System.Text.RegularExpressions;
using ByteBough.Core.Paths;

namespace ByteBough.Core.Apps;

/// <summary>
/// Works out an app's install folder from its registry entry. Many installers leave InstallLocation
/// empty, so the folder of its icon or uninstaller is the fallback, unless that folder is shared
/// (Windows, the Windows Installer cache, the Package Cache) and says nothing about where the app lives.
/// </summary>
public static partial class InstallFolderResolver
{
    public static string? Resolve(string? installLocation, string? displayIcon, string? uninstallString)
    {
        var location = Unquote(installLocation);
        if (location is not null && IsFullyQualified(location))
        {
            return TrimFolder(location);
        }

        return FolderOf(ExecutablePath(displayIcon, isIcon: true)) ?? FolderOf(ExecutablePath(uninstallString, isIcon: false));
    }

    /// <summary>"\"C:\Xyz\xyz.exe\",0" → C:\Xyz\xyz.exe; "C:\Xyz\uninst.exe /S" → C:\Xyz\uninst.exe.</summary>
    private static string? ExecutablePath(string? value, bool isIcon)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (text.StartsWith('"'))
        {
            var closing = text.IndexOf('"', 1);
            return closing > 1 ? text[1..closing] : text.Trim('"');
        }

        if (isIcon)
        {
            return IconIndex().Replace(text, "");
        }

        var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe >= 0 ? text[..(exe + 4)] : text;
    }

    private static string? FolderOf(string? filePath)
    {
        if (filePath is null || !IsFullyQualified(filePath) || IsSharedFolder(filePath))
        {
            return null;
        }

        var folder = WinPath.GetParent(filePath);
        return folder is null || WinPath.IsDriveRoot(folder) ? null : folder;
    }

    /// <summary>Folders many apps share: C:\Windows (msiexec, the Installer cache) and the Package Cache.</summary>
    private static bool IsSharedFolder(string path)
    {
        var names = path.Split(WinPath.Separator, StringSplitOptions.RemoveEmptyEntries);
        return (names.Length > 1 && names[1].Equals("Windows", StringComparison.OrdinalIgnoreCase))
            || path.Contains(@"\Package Cache\", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsFullyQualified(string path) =>
        (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == WinPath.Separator)
        || path.StartsWith(@"\\", StringComparison.Ordinal);

    private static string? Unquote(string? value)
    {
        var text = value?.Trim().Trim('"').Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string TrimFolder(string folder) => WinPath.IsDriveRoot(folder) ? folder : folder.TrimEnd(WinPath.Separator);

    [GeneratedRegex(@",\s*-?\d+\s*$")]
    private static partial Regex IconIndex();
}
