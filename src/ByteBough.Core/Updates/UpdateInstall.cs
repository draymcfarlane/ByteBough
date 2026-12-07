using ByteBough.Core.Paths;

namespace ByteBough.Core.Updates;

/// <summary>How this copy of ByteBough was installed, which decides how an update installs.</summary>
public enum InstallKind
{
    /// <summary>Not installed by Setup (a copied folder, or a build): it can't update itself.</summary>
    NotInstalled,
    PerUser,
    AllUsers,
}

public static class UpdateInstall
{
    /// <summary>
    /// Compares the app's folder with where Setup says it installed ByteBough, for this user
    /// and for everyone (Windows keeps both in its list of installed apps).
    /// </summary>
    public static InstallKind Detect(string appFolder, string? perUserLocation, string? allUsersLocation)
    {
        if (SameFolder(appFolder, allUsersLocation))
        {
            return InstallKind.AllUsers;
        }

        return SameFolder(appFolder, perUserLocation) ? InstallKind.PerUser : InstallKind.NotInstalled;
    }

    /// <summary>
    /// Setup's switches for an update: a small progress window only, no questions, close ByteBough if it's still
    /// open, the same scope as before, and open ByteBough again at the end (the installer's own /RELAUNCH=1).
    /// </summary>
    public static string Arguments(InstallKind kind, string logFile)
    {
        var scope = kind switch
        {
            InstallKind.PerUser => "/CURRENTUSER",
            InstallKind.AllUsers => "/ALLUSERS",
            _ => throw new ArgumentException("A copy Setup didn't install can't be updated by Setup.", nameof(kind)),
        };

        return $"/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RELAUNCH=1 {scope} /LOG=\"{logFile}\"";
    }

    private static bool SameFolder(string folder, string? other) =>
        !string.IsNullOrWhiteSpace(other)
        && string.Equals(
            folder.TrimEnd(WinPath.Separator),
            other.TrimEnd(WinPath.Separator),
            StringComparison.OrdinalIgnoreCase);
}
