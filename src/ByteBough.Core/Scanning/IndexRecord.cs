namespace ByteBough.Core.Scanning;

/// <summary>
/// One name of one file or folder, as a drive's file index lists it. A hard-linked file has one record per name,
/// all with the same <see cref="FileId"/>; <see cref="ParentId"/> is the file ID of the folder the name is in.
/// </summary>
public readonly record struct IndexRecord(
    ulong FileId,
    ulong ParentId,
    string Name,
    bool IsFolder,
    long LogicalSize,
    long AllocatedSize,
    FileAttributes Attributes,
    uint ReparseTag,
    DateTime LastWriteUtc,
    DateTime LastAccessUtc);
