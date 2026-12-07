using ByteBough.Core.Paths;

namespace ByteBough.Core.Settings;

public enum SaveFolderProblem
{
    None,

    /// <summary>Refused: result files hold every file name on the drive, and they'd sit on another computer.</summary>
    NetworkFolder,

    /// <summary>Allowed with a warning: the cloud service would upload the file and folder names (safety rule 6).</summary>
    CloudSynced,
}

/// <summary>Checks a folder picked for saved scan results.</summary>
public static class SaveFolderCheck
{
    /// <param name="cloudRoots">Folders a cloud service syncs, such as OneDrive's.</param>
    /// <param name="isNetworkDrive">True when the folder's drive letter is mapped to a network share.</param>
    public static SaveFolderProblem Check(string folder, IReadOnlyList<string> cloudRoots, bool isNetworkDrive)
    {
        var path = folder.Trim();

        // "\\?\UNC\server\share" is the long form of "\\server\share"; "\\?\C:\…" is just C:\.
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            return SaveFolderProblem.NetworkFolder;
        }

        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            path = path[4..];
        }

        if (isNetworkDrive || path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return SaveFolderProblem.NetworkFolder;
        }

        return cloudRoots.Any(root => !string.IsNullOrWhiteSpace(root) && WinPath.IsSameOrUnder(path, root.Trim()))
            ? SaveFolderProblem.CloudSynced
            : SaveFolderProblem.None;
    }
}
