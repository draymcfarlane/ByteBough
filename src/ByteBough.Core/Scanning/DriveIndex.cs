using ByteBough.Core.Paths;

namespace ByteBough.Core.Scanning;

/// <summary>
/// A whole drive's file index held in memory, answering folder listings the way the standard reader does, so the
/// walker scans it unchanged (fast scan). Built once, then only read, so many threads can read it at once.
/// </summary>
public sealed class DriveIndex : IDirectoryReader
{
    private static readonly DirectoryListing NotInIndex = new([], CouldNotRead: true);
    private static readonly DirectoryListing Empty = new([], CouldNotRead: false);

    private readonly string _root;
    private readonly ulong _rootId;

    // Each folder's children by the folder's file ID, in name order ignoring case (so a name can be binary-searched).
    private readonly Dictionary<ulong, List<DirectoryEntry>> _children = [];

    /// <param name="volumeRoot">The drive the records are from, such as "C:\".</param>
    /// <param name="rootId">The file ID of that drive's top folder.</param>
    public DriveIndex(string volumeRoot, ulong rootId, IEnumerable<IndexRecord> records)
    {
        ArgumentException.ThrowIfNullOrEmpty(volumeRoot);
        _root = volumeRoot.TrimEnd(WinPath.Separator);
        _rootId = rootId;

        foreach (var record in records)
        {
            // NTFS's top folder lists itself as its own parent. A folder inside itself would make the walk endless.
            if (record.FileId == record.ParentId)
            {
                continue;
            }

            if (!_children.TryGetValue(record.ParentId, out var siblings))
            {
                _children[record.ParentId] = siblings = [];
            }

            siblings.Add(new DirectoryEntry(record.Name, record.IsFolder, record.LogicalSize, record.AllocatedSize,
                record.Attributes, record.ReparseTag, record.LastWriteUtc, record.LastAccessUtc, record.FileId));
            Count++;
        }

        foreach (var siblings in _children.Values)
        {
            siblings.Sort(ByName);
        }

        Count -= LeaveOutRepeatedFolders();
    }

    /// <summary>How many names the index holds (a damaged index's repeated folders left out).</summary>
    public int Count { get; }

    /// <summary>The folder's children in name order. A path that isn't a folder in the index is <c>CouldNotRead</c>.</summary>
    public DirectoryListing Read(string folderPath)
    {
        if (FolderId(folderPath) is not { } id)
        {
            return NotInIndex;
        }

        return _children.TryGetValue(id, out var children) ? new DirectoryListing(children, CouldNotRead: false) : Empty;
    }

    /// <summary>
    /// Enters each folder ID once, from the top folder down, and leaves out any later folder with an ID already
    /// entered. On a healthy drive IDs are unique, so nothing goes; in a damaged index a folder claiming the ID of
    /// one above it would make the walk go round forever. Returns how many were left out.
    /// </summary>
    private int LeaveOutRepeatedFolders()
    {
        var leftOut = 0;
        var entered = new HashSet<ulong> { _rootId };
        var queue = new Queue<ulong>();
        queue.Enqueue(_rootId);
        while (queue.TryDequeue(out var id))
        {
            if (!_children.TryGetValue(id, out var children))
            {
                continue;
            }

            leftOut += children.RemoveAll(e => e.IsFolder && !entered.Add(e.FileId));
            foreach (var child in children)
            {
                if (child.IsFolder)
                {
                    queue.Enqueue(child.FileId); // every folder still here was entered just now
                }
            }
        }

        return leftOut;
    }

    private static int ByName(DirectoryEntry a, DirectoryEntry b)
    {
        var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        return byName != 0 ? byName : a.FileId.CompareTo(b.FileId);
    }

    /// <summary>The file ID of the folder at <paramref name="path"/>, matched ignoring case and a trailing \.</summary>
    private ulong? FolderId(string path)
    {
        var trimmed = path.TrimEnd(WinPath.Separator);
        if (!trimmed.StartsWith(_root, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rest = trimmed[_root.Length..];
        if (rest.Length == 0)
        {
            return _rootId;
        }

        if (rest[0] != WinPath.Separator)
        {
            return null; // C:\UsersX isn't under C:\Users
        }

        var id = _rootId;
        foreach (var name in rest[1..].Split(WinPath.Separator))
        {
            if (name.Length == 0 || ChildFolder(id, name) is not { } child)
            {
                return null;
            }

            id = child;
        }

        return id;
    }

    private ulong? ChildFolder(ulong parentId, string name)
    {
        if (!_children.TryGetValue(parentId, out var children))
        {
            return null;
        }

        // The first child with this name (ignoring case); the folders among those are checked below.
        int low = 0, high = children.Count;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            if (string.Compare(children[middle].Name, name, StringComparison.OrdinalIgnoreCase) < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        // In a case-sensitive folder (made by WSL, say) "Foo" and "foo" are two folders, so the exact name wins.
        ulong? anyCase = null;
        for (var i = low; i < children.Count && string.Equals(children[i].Name, name, StringComparison.OrdinalIgnoreCase); i++)
        {
            if (!children[i].IsFolder)
            {
                continue;
            }

            if (string.Equals(children[i].Name, name, StringComparison.Ordinal))
            {
                return children[i].FileId;
            }

            anyCase ??= children[i].FileId;
        }

        return anyCase;
    }
}
