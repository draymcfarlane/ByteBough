using ByteBough.Core.Scanning;

namespace ByteBough.Core.Tests.Fakes;

/// <summary>
/// The fake-drive generator: an in-memory drive that answers <see cref="IDirectoryReader.Read"/>
/// so the walker, labels and Explorer logic can be tested anywhere, including Docker.
/// Paths are relative to the root, Windows-style: <c>.File(@"Users\you\a.txt", 100)</c>.
/// </summary>
public sealed class FakeDrive : IDirectoryReader
{
    public const uint MountPointTag = 0xA0000003; // junction
    public const uint CloudTag = 0x9000601A;      // OneDrive-style cloud files tag

    private static readonly DateTime DefaultTime = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    private readonly Dictionary<string, List<DirectoryEntry>> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _junctionTargets = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _denied = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _throwing = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _readsByFolder = new(StringComparer.OrdinalIgnoreCase);
    private ulong _nextFileId = 1;
    private int _readCount;

    public FakeDrive(string root = @"C:\")
    {
        Root = root;
        _folders[root] = [];
    }

    public string Root { get; }

    /// <summary>How many folders have been read so far.</summary>
    public int ReadCount => Volatile.Read(ref _readCount);

    /// <summary>How many times the folder at <paramref name="relativePath"/> was read ("" for the root).</summary>
    public int ReadsOf(string relativePath) => _readsByFolder.TryGetValue(Full(relativePath), out var reads) ? reads : 0;

    /// <summary>Called after each read with the running count (e.g. to cancel a scan midway).</summary>
    public Action<int>? OnRead { get; set; }

    public FakeDrive File(string path, long size, long? logicalSize = null, DateTime? lastWriteUtc = null,
        FileAttributes attributes = FileAttributes.Normal, DateTime? lastAccessUtc = null)
    {
        AddEntry(path, new DirectoryEntry(NameOf(path), false, logicalSize ?? size, size, attributes, 0,
            lastWriteUtc ?? DefaultTime, lastAccessUtc ?? lastWriteUtc ?? DefaultTime, _nextFileId++));
        return this;
    }

    public FakeDrive Folder(string path)
    {
        EnsureFolder(Full(path));
        return this;
    }

    /// <summary>A junction (folder reparse point) whose contents are the target folder's, like the real thing.</summary>
    public FakeDrive Junction(string path, string target)
    {
        AddEntry(path, new DirectoryEntry(NameOf(path), true, 0, 0, FileAttributes.Directory | FileAttributes.ReparsePoint,
            MountPointTag, DefaultTime, DefaultTime, _nextFileId++));
        _junctionTargets[Full(path)] = Full(target);
        return this;
    }

    /// <summary>
    /// A Windows bind link: an ordinary-looking folder (no reparse point) that shows another folder, with that folder's
    /// file ID. Windows 11 uses these for some app packages, such as an app's LocalCache showing AppData.
    /// </summary>
    public FakeDrive BindLink(string path, string target)
    {
        var shown = FindEntry(Full(target));
        AddEntry(path, shown with { Name = NameOf(path) });
        _junctionTargets[Full(path)] = Full(target);
        return this;
    }

    /// <summary>A second name for an existing file: same file ID, same size.</summary>
    public FakeDrive HardLink(string path, string sameAs)
    {
        var original = FindEntry(Full(sameAs));
        AddEntry(path, original with { Name = NameOf(path) });
        return this;
    }

    /// <summary>An online-only OneDrive file: has a size, but nothing allocated on disk.</summary>
    public FakeDrive CloudFile(string path, long logicalSize)
    {
        AddEntry(path, new DirectoryEntry(NameOf(path), false, logicalSize, 0,
            FileAttributes.ReparsePoint | FileAttributes.Offline, CloudTag, DefaultTime, DefaultTime, _nextFileId++));
        return this;
    }

    /// <summary>A folder that is a cloud-files reparse point (OneDrive). Its contents are real.</summary>
    public FakeDrive CloudFolder(string path)
    {
        string full = Full(path);
        AddEntry(path, new DirectoryEntry(NameOf(path), true, 0, 0, FileAttributes.Directory | FileAttributes.ReparsePoint,
            CloudTag, DefaultTime, DefaultTime, _nextFileId++));
        _folders.TryAdd(full, []);
        return this;
    }

    /// <summary>
    /// A folder reparse point whose kind (tag) isn't known: fast scan finds its data stored elsewhere on the drive, so
    /// it could be a junction or a OneDrive folder. Files can be added inside it, as if it were a real folder.
    /// </summary>
    public FakeDrive UnknownLink(string path)
    {
        string full = Full(path);
        AddEntry(path, new DirectoryEntry(NameOf(path), true, 0, 0, FileAttributes.Directory | FileAttributes.ReparsePoint,
            0, DefaultTime, DefaultTime, _nextFileId++));
        _folders.TryAdd(full, []);
        return this;
    }

    /// <summary>A folder the scanner isn't allowed to read.</summary>
    public FakeDrive Denied(string path)
    {
        Folder(path);
        _denied.Add(Full(path));
        return this;
    }

    /// <summary>A folder whose read throws, breaking the reader contract (to test the walker's defence).</summary>
    public FakeDrive Throws(string path)
    {
        Folder(path);
        _throwing.Add(Full(path));
        return this;
    }

    /// <summary>
    /// The root folder's ID in <see cref="IndexRecords"/>: NTFS's root is file record 5 with sequence number 5. The
    /// fake numbers its own items from 1, so none can share the root's ID.
    /// </summary>
    public const ulong RootId = 0x0005_0000_0000_0005;

    /// <summary>
    /// The drive as a file index lists it: one record per name, pointing at its folder's ID. A junction is a folder
    /// with nothing under it, as in the real index (its contents belong to its target).
    /// </summary>
    public IReadOnlyList<IndexRecord> IndexRecords()
    {
        var ids = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase) { [Root] = RootId };
        foreach (var (folder, entries) in _folders)
        {
            foreach (var entry in entries.Where(e => e.IsFolder))
            {
                ids[Child(folder, entry.Name)] = entry.FileId;
            }
        }

        return
        [
            .. _folders.SelectMany(f => f.Value.Select(e => new IndexRecord(e.FileId, ids[f.Key], e.Name, e.IsFolder,
                e.LogicalSize, e.AllocatedSize, e.Attributes, e.ReparseTag, e.LastWriteUtc, e.LastAccessUtc))),
        ];
    }

    /// <summary>Every folder's full path (the root included), for reading each one.</summary>
    public IReadOnlyList<string> FolderPaths => [.. _folders.Keys];

    private static string Child(string folder, string name) => folder.EndsWith('\\') ? folder + name : folder + "\\" + name;

    public DirectoryListing Read(string folderPath)
    {
        int count = Interlocked.Increment(ref _readCount);
        _readsByFolder.AddOrUpdate(folderPath, 1, (_, reads) => reads + 1);
        try
        {
            if (_throwing.Contains(folderPath))
            {
                throw new IOException("fake failure");
            }

            if (_denied.Contains(folderPath))
            {
                return new DirectoryListing([], CouldNotRead: true);
            }

            string actual = _junctionTargets.TryGetValue(folderPath, out var target) ? target : folderPath;
            return _folders.TryGetValue(actual, out var entries)
                ? new DirectoryListing(entries.ToArray(), CouldNotRead: false)
                : new DirectoryListing([], CouldNotRead: true);
        }
        finally
        {
            OnRead?.Invoke(count);
        }
    }

    private void AddEntry(string relativePath, DirectoryEntry entry)
    {
        string full = Full(relativePath);
        string parent = EnsureFolder(ParentOf(full));
        _folders[parent].Add(entry);
    }

    private string EnsureFolder(string full)
    {
        if (_folders.ContainsKey(full))
        {
            return full;
        }

        string parent = EnsureFolder(ParentOf(full));
        _folders[parent].Add(new DirectoryEntry(NameOf(full), true, 0, 0, FileAttributes.Directory, 0,
            DefaultTime, DefaultTime, _nextFileId++));
        _folders[full] = [];
        return full;
    }

    private DirectoryEntry FindEntry(string full) =>
        _folders[ParentOf(full)].Single(e => string.Equals(e.Name, NameOf(full), StringComparison.OrdinalIgnoreCase));

    private string Full(string relativePath) =>
        relativePath.Length == 0 ? Root : Root.EndsWith('\\') ? Root + relativePath : Root + "\\" + relativePath;

    private string ParentOf(string full)
    {
        int cut = full.LastIndexOf('\\');
        string parent = full[..cut];
        return parent.Length < Root.Length ? Root : parent;
    }

    private static string NameOf(string path) => path[(path.LastIndexOf('\\') + 1)..];
}
