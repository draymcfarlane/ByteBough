namespace ByteBough.Windows.Folders;

/// <summary>Facts about where a folder lives, for checking the folder picked for saved scan results.</summary>
public sealed class FolderLocationInfo
{
    // OneDrive sets these for the signed-in user: personal, personal again, and work or school.
    private static readonly string[] OneDriveVariables = ["OneDrive", "OneDriveConsumer", "OneDriveCommercial"];

    /// <summary>The OneDrive folders on this PC (none if OneDrive isn't set up).</summary>
    public IReadOnlyList<string> CloudRoots() =>
        OneDriveVariables
            .Select(Environment.GetEnvironmentVariable)
            .OfType<string>()
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>True when the folder is on a network share, by UNC path or a mapped drive letter.</summary>
    public bool IsNetworkDrive(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            if (string.IsNullOrEmpty(root))
            {
                return false;
            }

            return root.StartsWith(@"\\", StringComparison.Ordinal) && !root.StartsWith(@"\\?\", StringComparison.Ordinal)
                || new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }
}
