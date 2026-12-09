using System.Security.AccessControl;
using System.Security.Principal;

namespace ByteBough.Windows.Scanning;

/// <summary>
/// Whether fast scan's helper may start from where ByteBough runs. The helper is ByteBough.exe itself, started as
/// admin, so if programs running as you can change its folder (a "just me" install in %LOCALAPPDATA%\Programs), one
/// could swap the file and be given admin the next time you say Yes. An all-users install in Program Files needs
/// admin to change, so it's safe. This only reads the folders' permissions; it never tries to write.
/// </summary>
public static class HelperFolder
{
    // Changing the file: writing it, renaming or deleting it, or rewriting its permissions or owner.
    private const FileSystemRights FileRights = FileSystemRights.WriteData | FileSystemRights.AppendData
        | FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | GenericWriteOrAll;

    // Changing its folder: adding a file (a DLL ByteBough would load) or folder, removing what's inside, or the above.
    private const FileSystemRights FolderRights = FileRights | FileSystemRights.DeleteSubdirectoriesAndFiles;

    // Replacing the whole folder through the one above it: removing (or renaming) what's inside, or its permissions.
    private const FileSystemRights ParentRights = FileSystemRights.DeleteSubdirectoriesAndFiles
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | GenericWriteOrAll;

    private const FileSystemRights GenericWriteOrAll = (FileSystemRights)0x40000000 | (FileSystemRights)0x10000000;

    // Only these may change it: administrators, Windows itself, and Windows' installer service.
    private static readonly SecurityIdentifier[] AdminsOnly =
    [
        new(WellKnownSidType.BuiltinAdministratorsSid, null),
        new(WellKnownSidType.LocalSystemSid, null),
        new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"), // NT SERVICE\TrustedInstaller
        new(WellKnownSidType.CreatorOwnerSid, null), // stands for whoever creates something later, never anyone now
    ];

    /// <summary>True when the helper may start from <paramref name="exePath"/> (ByteBough.exe): only admins can change it.</summary>
    public static bool IsSafe(string? exePath) => exePath is not null && !CanBeChangedWithoutAdmin(exePath);

    /// <summary>
    /// True when an account other than administrators can change <paramref name="exePath"/>, add files beside it, or
    /// replace its folder; also when that can't be checked (a missing file, say), since the helper mustn't start then.
    /// </summary>
    public static bool CanBeChangedWithoutAdmin(string exePath)
    {
        try
        {
            var file = new FileInfo(exePath);
            if (!file.Exists || file.Directory is not { } folder)
            {
                return true;
            }

            return OthersCan(file.GetAccessControl(), FileRights)
                || OthersCan(folder.GetAccessControl(), FolderRights)
                || (folder.Parent is { } parent && OthersCan(parent.GetAccessControl(), ParentRights));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return true;
        }
    }

    /// <summary>
    /// True when something other than admins owns the item (an owner can always rewrite its permissions), or is
    /// allowed any of <paramref name="rights"/> on the item itself. Deny entries are ignored, so this errs towards "can".
    /// </summary>
    private static bool OthersCan(FileSystemSecurity security, FileSystemRights rights)
    {
        if (security.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner || !IsAdminOnly(owner))
        {
            return true;
        }

        foreach (FileSystemAccessRule rule in security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType == AccessControlType.Allow
                && !rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)
                && (rule.FileSystemRights & rights) != 0
                && rule.IdentityReference is SecurityIdentifier who
                && !IsAdminOnly(who))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAdminOnly(SecurityIdentifier who) => Array.Exists(AdminsOnly, admin => admin.Equals(who));
}
