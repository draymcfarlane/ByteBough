namespace ByteBough.Core.Scanning;

/// <summary>A snapshot of a running scan, for the Scanning screen's tiles.</summary>
/// <param name="LabeledBytes">Bytes found whose label isn't Unknown ("Labeled so far").</param>
/// <param name="CurrentPath">The folder most recently started.</param>
public readonly record struct ScanProgress(
    long Files,
    long Folders,
    long BytesFound,
    long LabeledBytes,
    string CurrentPath,
    int UnreadableFolders,
    bool IsPreparing = false);
