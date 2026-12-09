using System.Globalization;

namespace ByteBough.Core.Scanning;

/// <summary>What the Scanning screen and Explorer say about fast scan: while the index is read, and why a scan isn't fast.</summary>
public static class FastScanWording
{
    /// <summary>Shown while the helper reads the index. {0} is the drive, such as "C:".</summary>
    public const string Preparing = "Reading {0}'s file index…";
    public const string Declined = "Fast scan needs admin permission, so this is a standard scan.";
    public const string NotSupported = "This drive can't be fast-scanned (it isn't NTFS), so this is a standard scan.";
    public const string NetworkFolder = "Network folders use the standard scan.";
    public const string Failed = "Fast scan didn't work this time, so this is a standard scan.";
    public const string UnsafeInstall = "Fast scan needs ByteBough installed for all users, so this is a standard scan.";
    public const string LinkedFolder = "This folder is reached through a link to another place, so this is a standard scan.";

    /// <summary>"Reading C:'s file index…" for the drive <paramref name="volumeRoot"/> ("C:\").</summary>
    public static string PreparingFor(string volumeRoot) =>
        string.Format(CultureInfo.InvariantCulture, Preparing, volumeRoot.TrimEnd('\\').ToUpperInvariant());

    /// <summary>Why a scan isn't fast, from what the helper answered; null when the index came back.</summary>
    public static string? NoteFor(DriveIndexStatus status) => status switch
    {
        DriveIndexStatus.Ok => null,
        DriveIndexStatus.AccessDenied => Declined,
        DriveIndexStatus.NotSupported => NotSupported,
        _ => Failed,
    };
}
