namespace ByteBough.Core.Scanning;

/// <summary>One item in a folder listing, as the file system reports it.</summary>
/// <param name="LogicalSize">The file's length in bytes.</param>
/// <param name="AllocatedSize">Bytes actually used on disk (0 for online-only cloud files).</param>
/// <param name="ReparseTag">For reparse points (junctions, symlinks, cloud files): what kind it is.</param>
/// <param name="FileId">The file system's ID for the file; hard links share it. 0 when unknown.</param>
public readonly record struct DirectoryEntry(
    string Name,
    bool IsFolder,
    long LogicalSize,
    long AllocatedSize,
    FileAttributes Attributes,
    uint ReparseTag,
    DateTime LastWriteUtc,
    DateTime LastAccessUtc,
    ulong FileId);
