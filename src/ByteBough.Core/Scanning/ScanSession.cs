using System.Diagnostics;

namespace ByteBough.Core.Scanning;

public enum ScanOutcome
{
    Completed,
    Cancelled,
}

/// <summary>
/// A scan in progress (or finished). <see cref="Root"/> is live: the tree fills in while the scan runs.
/// The UI polls <see cref="GetProgress"/> on a timer rather than being called back for every file.
/// </summary>
public sealed class ScanSession
{
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private long _files;
    private long _folders;
    private long _bytesFound;
    private long _labeledBytes;
    private int _unreadableFolders;
    private string _currentPath;
    private volatile bool _preparing;

    internal ScanSession(ScanRequest request, ScanNode root)
    {
        Request = request;
        Root = root;
        _currentPath = request.RootPath;
    }

    /// <summary>A finished scan read back from a saved results file, so Explorer can show it like a fresh one.</summary>
    public static ScanSession FromSaved(ScanRequest request, ScanNode root, ScanOutcome outcome, DateTime scannedUtc)
    {
        var session = new ScanSession(request, root) { Completion = Task.FromResult(outcome), ScannedUtc = scannedUtc };
        session.StopClock();
        session.AddFound(root.FileCount, root.FolderCount, root.SizeOnDisk, labeledBytes: 0);
        return session;
    }

    public ScanRequest Request { get; }

    /// <summary>When the scan finished, or when a saved one was made: the date its results are saved with. Null while it runs.</summary>
    public DateTime? ScannedUtc { get; private set; }

    public ScanNode Root { get; }

    /// <summary>Finishes when the scan completes or is cancelled. The tree stays usable either way.</summary>
    public Task<ScanOutcome> Completion { get; internal set; } = null!; // set by the walker before Start returns

    /// <summary>True only when the scan finished and read everything (not cancelled, not failed).</summary>
    public bool IsFullyScanned => Completion is { IsCompletedSuccessfully: true, Result: ScanOutcome.Completed };

    public TimeSpan Elapsed => _stopwatch.Elapsed;

    /// <summary>How this scan reads the drive. Settled once <see cref="IsPreparing"/> is false.</summary>
    public ScanMethod Method { get; private set; }

    /// <summary>Why the scan reads the drive the way it does, when that's worth saying (fast scan wasn't possible, say).</summary>
    public string? MethodNote { get; private set; }

    /// <summary>True while the scan is still choosing how to read the drive (fast scan reading the index), before any folder is read.</summary>
    public bool IsPreparing => _preparing;

    public ScanProgress GetProgress() => new(
        Interlocked.Read(ref _files),
        Interlocked.Read(ref _folders),
        Interlocked.Read(ref _bytesFound),
        Interlocked.Read(ref _labeledBytes),
        Volatile.Read(ref _currentPath),
        Volatile.Read(ref _unreadableFolders),
        _preparing);

    internal void StartPreparing() => _preparing = true;

    /// <summary>The reader is chosen. Method and note are set before preparing ends, so whoever sees it end sees them.</summary>
    internal void FinishPreparing(ScanMethod method, string? note)
    {
        Method = method;
        MethodNote = note;
        _preparing = false;
    }

    internal void SetCurrentPath(string path) => Volatile.Write(ref _currentPath, path);

    internal void AddFound(long files, long folders, long bytes, long labeledBytes)
    {
        Interlocked.Add(ref _files, files);
        Interlocked.Add(ref _folders, folders);
        Interlocked.Add(ref _bytesFound, bytes);
        Interlocked.Add(ref _labeledBytes, labeledBytes);
    }

    internal void AddUnreadableFolder() => Interlocked.Increment(ref _unreadableFolders);

    internal void StopClock()
    {
        _stopwatch.Stop();
        ScannedUtc ??= DateTime.UtcNow;
    }
}
