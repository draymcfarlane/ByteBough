namespace ByteBough.Core.Labels;

/// <summary>What ByteBough thinks an item is. Shown as a colored chip in Explorer.</summary>
public enum LabelKind
{
    /// <summary>The root of a scanned drive.</summary>
    Drive,

    /// <summary>Part of Windows. Never selectable.</summary>
    System,

    /// <summary>Program Files: a container of installed apps.</summary>
    InstalledApps,

    /// <summary>AppData, ProgramData: settings and data apps keep for you.</summary>
    AppData,

    /// <summary>Belongs to an installed app.</summary>
    AppOwned,

    /// <summary>Rebuilds itself when needed.</summary>
    Cache,

    /// <summary>Temporary files; old ones are safe to remove.</summary>
    Temp,

    /// <summary>Your own files.</summary>
    YourFiles,

    /// <summary>No rule recognizes it.</summary>
    Unknown,

    /// <summary>Your file, with the same contents as one that's kept. Set by Suggestions.</summary>
    Duplicate,

    /// <summary>Your file, which looks like an older version of a newer one beside it. Set by Suggestions.</summary>
    LikelyVersion,

    /// <summary>Your file in Downloads, unused for over a year or an installer for an app you have. Set by Suggestions.</summary>
    OldDownload,

    /// <summary>Inside another account's user folder. Never selectable.</summary>
    OtherAccount,

    /// <summary>A folder the user chose never to scan: listed, never read. Never selectable.</summary>
    NotScanned,
}
