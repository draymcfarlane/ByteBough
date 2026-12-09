using ByteBough.Core.Labels;
using ByteBough.Core.Paths;

namespace ByteBough.Core.Scanning;

public enum NodeKind
{
    File,
    Folder,

    /// <summary>The "Space ByteBough couldn't read" row: used space the scan couldn't account for.</summary>
    UnreadableSpace,
}

/// <summary>
/// One file or folder in a scan. Folder sizes and counts include everything below them and grow
/// while the scan runs, so they are safe to read from the UI thread at any time.
/// </summary>
/// <remarks>
/// A drive can hold a million of these, so a node stores only its own name and a link to its
/// parent; the full path is rebuilt on demand.
/// </remarks>
public sealed class ScanNode
{
    private long _sizeOnDisk;
    private long _logicalSize;
    private long _fileCount;
    private long _folderCount;
    private ScanNode[] _children = [];
    private volatile bool _containsSystem;
    private volatile bool _couldNotRead;
    private volatile bool _holdsNotScanned;
    private volatile bool _holdsUnreadable;

    internal ScanNode(string name, ScanNode? parent, NodeKind kind, FileAttributes attributes, DateTime lastWriteUtc,
        DateTime? lastAccessUtc = null)
    {
        Name = name;
        Parent = parent;
        Kind = kind;
        Attributes = attributes;
        LastWriteUtc = lastWriteUtc;
        LastAccessUtc = lastAccessUtc ?? lastWriteUtc;
    }

    /// <summary>The item's own name; for the scan's root, the full root path ("C:\").</summary>
    public string Name { get; }

    /// <summary>The file ID the reader gave (0 if it gave none, and for the scan's root).</summary>
    internal ulong FileId { get; init; }

    public ScanNode? Parent { get; }

    public NodeKind Kind { get; }

    public bool IsFolder => Kind == NodeKind.Folder;

    public FileAttributes Attributes { get; }

    public DateTime LastWriteUtc { get; }

    /// <summary>
    /// When the item was last opened, as the file system reports it. Windows often doesn't keep this up
    /// to date (see LastAccessTracking in ByteBough.Windows); then it's usually the last-changed time.
    /// </summary>
    public DateTime LastAccessUtc { get; }

    public Label Label { get; internal set; } = Label.Pending;

    /// <summary>Bytes used on disk, including everything below a folder.</summary>
    public long SizeOnDisk => Interlocked.Read(ref _sizeOnDisk);

    /// <summary>The files' real length in bytes ("actual size"), including everything below a folder.</summary>
    public long LogicalSize => Interlocked.Read(ref _logicalSize);

    /// <summary>Files anywhere below this folder.</summary>
    public long FileCount => Interlocked.Read(ref _fileCount);

    /// <summary>Folders anywhere below this folder (not counting itself).</summary>
    public long FolderCount => Interlocked.Read(ref _folderCount);

    /// <summary>True when the folder couldn't be listed (access denied, or it vanished).</summary>
    public bool CouldNotRead
    {
        get => _couldNotRead;
        internal set => _couldNotRead = value;
    }

    /// <summary>True for a folder the user chose never to scan: listed, never read, size 0.</summary>
    public bool NotScanned { get; internal set; }

    /// <summary>
    /// True when a folder the user chose never to scan is somewhere below this folder, so it can't be ticked as a
    /// whole: what's inside the skipped folder is unknown.
    /// </summary>
    public bool HoldsNotScanned => _holdsNotScanned;

    /// <summary>
    /// True when a folder ByteBough couldn't read is somewhere below this folder, so it can't be ticked as a whole:
    /// what's inside the unreadable folder is unknown.
    /// </summary>
    public bool HoldsUnreadable => _holdsUnreadable;

    /// <summary>
    /// True when a System item, or a folder Windows uses (<see cref="Labels.Label.Protected"/>), is somewhere below
    /// this folder, so the folder can't be ticked.
    /// </summary>
    public bool ContainsSystem => _containsSystem;

    /// <summary>Contents of a folder, in the order the file system listed them. Empty until the folder is read.</summary>
    public IReadOnlyList<ScanNode> Children => Volatile.Read(ref _children);

    public string FullPath => Parent is null ? Name : WinPath.Combine(Parent.FullPath, Name);

    public override string ToString() => FullPath;

    internal void SetOwnSize(long sizeOnDisk, long logicalSize)
    {
        _sizeOnDisk = sizeOnDisk;
        _logicalSize = logicalSize;
    }

    /// <summary>Sets the file and folder counts directly, for a tree read back from a saved results file.</summary>
    internal void SetCounts(long files, long folders)
    {
        _fileCount = files;
        _folderCount = folders;
    }

    /// <summary>Forgets the "contains a System item" mark, before the tree is labeled again.</summary>
    internal void ClearContainsSystem() => _containsSystem = false;

    /// <summary>Adds totals found directly in this folder to it and to every folder above it.</summary>
    internal void AddToSelfAndAncestors(long sizeOnDisk, long logicalSize, long files, long folders)
    {
        if ((sizeOnDisk | logicalSize | files | folders) == 0)
        {
            return;
        }

        for (var node = this; node is not null; node = node.Parent)
        {
            if (sizeOnDisk != 0)
            {
                Interlocked.Add(ref node._sizeOnDisk, sizeOnDisk);
            }

            if (logicalSize != 0)
            {
                Interlocked.Add(ref node._logicalSize, logicalSize);
            }

            if (files != 0)
            {
                Interlocked.Add(ref node._fileCount, files);
            }

            if (folders != 0)
            {
                Interlocked.Add(ref node._folderCount, folders);
            }
        }
    }

    /// <summary>Marks every folder above this node as containing a System item.</summary>
    internal void MarkAncestorsContainSystem()
    {
        // Stop at the first ancestor already marked: everything above it is (or is about to be) marked too.
        for (var node = Parent; node is not null && !node._containsSystem; node = node.Parent)
        {
            node._containsSystem = true;
        }
    }

    /// <summary>Marks every folder above this node as holding a folder that wasn't scanned.</summary>
    internal void MarkAncestorsHoldNotScanned()
    {
        for (var node = Parent; node is not null && !node._holdsNotScanned; node = node.Parent)
        {
            node._holdsNotScanned = true;
        }
    }

    /// <summary>Marks every folder above this node as holding a folder that couldn't be read.</summary>
    internal void MarkAncestorsHoldUnreadable()
    {
        for (var node = Parent; node is not null && !node._holdsUnreadable; node = node.Parent)
        {
            node._holdsUnreadable = true;
        }
    }

    internal void PublishChildren(ScanNode[] children) => Volatile.Write(ref _children, children);
}
