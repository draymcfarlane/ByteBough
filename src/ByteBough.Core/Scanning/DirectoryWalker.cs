using System.Threading.Channels;
using ByteBough.Core.Labels;
using ByteBough.Core.Paths;

namespace ByteBough.Core.Scanning;

/// <summary>Walks a folder tree in parallel, building the live <see cref="ScanNode"/> tree.</summary>
/// <remarks>
/// Workers take folders from a shared queue; each folder is read by exactly one worker, which builds
/// that folder's child list on its own, publishes it in one assignment, then adds the folder's totals
/// to every ancestor with <see cref="Interlocked"/>. Nothing here touches the real disk: the
/// <see cref="IDirectoryReader"/> does that, so tests can use a fake drive.
/// </remarks>
public sealed class DirectoryWalker(IDirectoryReader reader, ILabeler labeler)
{
    public const string UnreadableSpaceName = "Space ByteBough couldn't read";

    internal static readonly Label UnreadableSpaceLabel = new(
        LabelKind.System,
        "System",
        "Used space ByteBough couldn't list, such as restore points, file system data and folders only "
            + "administrators can open. Windows manages it.",
        Selectable: false);

    private static readonly Label UnreadableSpaceWithSkippedLabel = UnreadableSpaceLabel with
    {
        Reason = UnreadableSpaceLabel.Reason + " It also includes folders you chose never to scan.",
    };

    /// <summary>A folder from Settings' "Never scan these folders": listed, never read.</summary>
    internal static readonly Label NotScannedLabel = new(
        LabelKind.NotScanned,
        "Not scanned",
        "You chose never to scan this folder. You can change this in Settings → Scanning.",
        Selectable: false);

    /// <summary>The "Space ByteBough couldn't read" label; its why also mentions skipped folders when there were any.</summary>
    internal static Label UnreadableSpaceLabelFor(bool skippedFolders) =>
        skippedFolders ? UnreadableSpaceWithSkippedLabel : UnreadableSpaceLabel;

    /// <summary>A standard scan: this walker's reader, folder by folder.</summary>
    public ScanSession Start(ScanRequest request, CancellationToken cancellationToken) =>
        Start(request, labeler, _ => Task.FromResult(new ReaderChoice(reader, ScanMethod.Standard, null)), cancellationToken);

    /// <summary>
    /// Starts a scan that first chooses how to read the drive (for fast scan, reading the whole index can take a
    /// while), then walks with that reader. The session says <see cref="ScanSession.IsPreparing"/> until it's chosen.
    /// Cancelling while choosing ends the scan as Cancelled; a chooser that throws fails it (Completion throws).
    /// </summary>
    public static ScanSession Start(ScanRequest request, ILabeler labeler,
        Func<CancellationToken, Task<ReaderChoice>> chooseReader, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(request.RootPath);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.MaxParallelism, 1);
        ArgumentNullException.ThrowIfNull(labeler);
        ArgumentNullException.ThrowIfNull(chooseReader);

        var root = new ScanNode(request.RootPath, parent: null, NodeKind.Folder, FileAttributes.Directory, DateTime.MinValue);
        var session = new ScanSession(request, root);
        session.StartPreparing();

        // Task.Run so neither choosing nor scanning ever runs on the caller's (UI) thread, even for a moment.
        session.Completion = Task.Run(() => ChooseThenWalkAsync(session, labeler, chooseReader, cancellationToken), CancellationToken.None);
        return session;
    }

    private static async Task<ScanOutcome> ChooseThenWalkAsync(ScanSession session, ILabeler labeler,
        Func<CancellationToken, Task<ReaderChoice>> chooseReader, CancellationToken cancellationToken)
    {
        ReaderChoice choice;
        try
        {
            choice = await chooseReader(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            session.FinishPreparing(ScanMethod.Standard, null);
            session.StopClock();
            return ScanOutcome.Cancelled;
        }
        catch
        {
            session.FinishPreparing(ScanMethod.Standard, null);
            session.StopClock();
            throw;
        }

        session.FinishPreparing(choice.Method, choice.Note);
        if (cancellationToken.IsCancellationRequested)
        {
            session.StopClock();
            return ScanOutcome.Cancelled;
        }

        return await new Walk(choice.Reader, labeler, session, cancellationToken).RunAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// True for the cloud-files tags OneDrive and similar apps put on placeholder folders
    /// (IO_REPARSE_TAG_CLOUD and its variants 0x9000101A to 0x9000F01A).
    /// </summary>
    public static bool IsCloudTag(uint reparseTag) => (reparseTag & 0xFFFF0FFF) == 0x9000001A;

    /// <summary>One run of the walker. Holds the shared queue and counters for a single scan.</summary>
    private sealed class Walk
    {
        private readonly IDirectoryReader _reader;
        private readonly ILabeler _labeler;
        private readonly ScanSession _session;
        private readonly CancellationToken _cancel;

        // Stops the workers when the user cancels or when a worker hits an unexpected error.
        private readonly CancellationTokenSource _stop;
        private readonly Channel<ScanNode> _queue = Channel.CreateUnbounded<ScanNode>();
        private readonly FileIdSet _seenFileIds = new();

        // "Never scan these folders", without trailing backslashes; matched ignoring case.
        private readonly HashSet<string> _neverScan;

        // Folders queued or being read. When it reaches zero the whole tree has been read.
        private int _outstanding;

        public Walk(IDirectoryReader reader, ILabeler labeler, ScanSession session, CancellationToken cancel)
        {
            _reader = reader;
            _labeler = labeler;
            _session = session;
            _cancel = cancel;
            _stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            _neverScan = new HashSet<string>(
                session.Request.NeverScan.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim().TrimEnd('\\')),
                StringComparer.OrdinalIgnoreCase);
        }

        public async Task<ScanOutcome> RunAsync()
        {
            try
            {
                var root = _session.Root;
                root.Label = _labeler.LabelFor(root);

                _outstanding = 1;
                _queue.Writer.TryWrite(root);

                var workers = new Task[_session.Request.MaxParallelism];
                for (var i = 0; i < workers.Length; i++)
                {
                    workers[i] = Task.Run(WorkAsync, CancellationToken.None);
                }

                await Task.WhenAll(workers).ConfigureAwait(false);

                if (_cancel.IsCancellationRequested)
                {
                    return ScanOutcome.Cancelled;
                }

                AddUnreadableSpace();
                return ScanOutcome.Completed;
            }
            finally
            {
                _session.StopClock();
                _stop.Dispose();
            }
        }

        private async Task WorkAsync()
        {
            var token = _stop.Token;
            try
            {
                while (await _queue.Reader.WaitToReadAsync(token).ConfigureAwait(false))
                {
                    // Cancellation is checked between folders, so a cancel takes effect after at most one folder per worker.
                    while (!token.IsCancellationRequested && _queue.Reader.TryRead(out var folder))
                    {
                        try
                        {
                            ReadFolder(folder);
                        }
                        finally
                        {
                            if (Interlocked.Decrement(ref _outstanding) == 0)
                            {
                                _queue.Writer.TryComplete();
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Cancelled by the user, or stopped because another worker failed: either way, just stop.
            }
            catch
            {
                // A bug, not a problem with one folder (those never throw out of ReadFolder).
                // Stop the other workers; the exception surfaces through Completion.
                await _stop.CancelAsync().ConfigureAwait(false);
                throw;
            }
        }

        private void ReadFolder(ScanNode folder)
        {
            var path = folder.FullPath;
            _session.SetCurrentPath(path);

            DirectoryListing listing;
            try
            {
                listing = _reader.Read(path);
            }
            catch (Exception)
            {
                // Readers shouldn't throw for one folder's problems, but if one does, that folder alone is lost.
                listing = new DirectoryListing([], CouldNotRead: true);
            }

            if (listing.CouldNotRead)
            {
                folder.CouldNotRead = true;
                folder.MarkAncestorsHoldUnreadable();
                _session.AddUnreadableFolder();
            }

            var entries = listing.Entries;
            var children = new ScanNode[entries.Count];
            List<ScanNode>? subfolders = null;
            long sizeOnDisk = 0, logicalSize = 0, files = 0, folders = 0, labeledBytes = 0;

            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var child = new ScanNode(entry.Name, folder, entry.IsFolder ? NodeKind.Folder : NodeKind.File,
                    entry.Attributes, entry.LastWriteUtc, entry.LastAccessUtc) { FileId = entry.FileId };
                ScanNode? linkedTo = null;

                if (!entry.IsFolder)
                {
                    // A hard-linked file appears under several names but uses its space once.
                    var counted = entry.FileId == 0 || _seenFileIds.Add(entry.FileId);
                    var onDisk = counted ? entry.AllocatedSize : 0;
                    var logical = counted ? entry.LogicalSize : 0;
                    child.SetOwnSize(onDisk, logical);
                    sizeOnDisk += onDisk;
                    logicalSize += logical;
                    files++;
                }
                else
                {
                    folders++;
                    linkedTo = FolderAboveWithId(folder, entry.FileId);
                    if (IsNeverScan(path, entry.Name))
                    {
                        // Listed, never read: its size stays 0 and nothing above it can be ticked as a whole.
                        child.NotScanned = true;
                        child.MarkAncestorsHoldNotScanned();
                    }
                    else if (IsUnknownLink(entry))
                    {
                        // A link whose kind fast scan couldn't read (a junction, or a OneDrive folder?): its contents
                        // are unknown, so like an unreadable folder it isn't entered and can't be ticked as a whole.
                        child.CouldNotRead = true;
                        child.MarkAncestorsHoldUnreadable();
                        _session.AddUnreadableFolder();
                    }
                    else if (ShouldEnter(entry) && linkedTo is null)
                    {
                        (subfolders ??= []).Add(child);
                    }
                }

                // Labeled after its parent (which was labeled when it was found) and before its own children.
                child.Label = child.NotScanned ? NotScannedLabel
                    : linkedTo is null ? _labeler.LabelFor(child)
                    : LinkedFolderLabel(linkedTo);
                if (child.Label.Kind == LabelKind.System || child.Label.Protected)
                {
                    child.MarkAncestorsContainSystem();
                }

                if (!entry.IsFolder && child.Label.Kind != LabelKind.Unknown)
                {
                    labeledBytes += child.SizeOnDisk;
                }

                children[i] = child;
            }

            folder.PublishChildren(children);
            folder.AddToSelfAndAncestors(sizeOnDisk, logicalSize, files, folders);
            _session.AddFound(files, folders, sizeOnDisk, labeledBytes);

            if (subfolders is not null)
            {
                // Count the new folders before queuing them, so _outstanding can't reach zero early.
                Interlocked.Add(ref _outstanding, subfolders.Count);
                foreach (var subfolder in subfolders)
                {
                    _queue.Writer.TryWrite(subfolder);
                }
            }
        }

        /// <summary>
        /// The folder (this one or one above it) with the file ID <paramref name="fileId"/>, if any. A folder that
        /// shows one of the folders it sits in is a Windows bind link: an app package's LocalCache can show AppData
        /// itself, with AppData's ID and no reparse point. Walking into it would count that folder twice.
        /// </summary>
        private static ScanNode? FolderAboveWithId(ScanNode folder, ulong fileId)
        {
            if (fileId == 0)
            {
                return null; // the reader gives no IDs (FAT drives)
            }

            for (var node = folder; node is not null; node = node.Parent)
            {
                if (node.FileId == fileId)
                {
                    return node;
                }
            }

            return null;
        }

        /// <summary>
        /// A bind link is listed but never entered, and it can't be ticked, nor can any folder holding it: cleaning
        /// it up could reach the folder it shows.
        /// </summary>
        private static Label LinkedFolderLabel(ScanNode shown) => new(
            LabelKind.System,
            "Linked folder",
            $"Windows also shows {shown.FullPath} here. ByteBough counts it there, and leaves this link alone.",
            Selectable: false);

        /// <summary>True when the folder <paramref name="name"/> in <paramref name="folderPath"/> is on the never-scan list.</summary>
        private bool IsNeverScan(string folderPath, string name) =>
            _neverScan.Count > 0 && _neverScan.Contains(WinPath.Combine(folderPath, name));

        /// <summary>
        /// Junctions and symbolic links are listed but not entered: they point at space that's counted
        /// elsewhere (or at their own parent, which would loop forever). Cloud folders are real folders.
        /// </summary>
        private static bool ShouldEnter(DirectoryEntry folder) =>
            !folder.Attributes.HasFlag(FileAttributes.ReparsePoint) || IsCloudTag(folder.ReparseTag);

        /// <summary>A reparse point with no tag: fast scan found its data stored elsewhere on the drive and didn't read it.</summary>
        private static bool IsUnknownLink(DirectoryEntry folder) =>
            folder.Attributes.HasFlag(FileAttributes.ReparsePoint) && folder.ReparseTag == 0;

        private void AddUnreadableSpace()
        {
            var root = _session.Root;
            if (_session.Request.ExpectedBytes is not { } expected || expected <= root.SizeOnDisk)
            {
                return;
            }

            var missing = expected - root.SizeOnDisk;
            var node = new ScanNode(UnreadableSpaceName, root, NodeKind.UnreadableSpace, FileAttributes.None, DateTime.MinValue)
            {
                Label = UnreadableSpaceLabelFor(skippedFolders: root.HoldsNotScanned),
            };
            node.SetOwnSize(missing, missing);
            node.MarkAncestorsContainSystem();

            root.PublishChildren([.. root.Children, node]);
            root.AddToSelfAndAncestors(missing, missing, files: 0, folders: 0);
        }
    }

    /// <summary>
    /// The file IDs counted so far. Split into stripes, each with its own lock, so parallel workers
    /// rarely wait for each other.
    /// </summary>
    private sealed class FileIdSet
    {
        private const int StripeCount = 64;
        private readonly HashSet<ulong>[] _stripes = Enumerable.Range(0, StripeCount).Select(_ => new HashSet<ulong>()).ToArray();

        /// <summary>Adds the ID; false if it was already there.</summary>
        public bool Add(ulong fileId)
        {
            var stripe = _stripes[(int)(fileId % StripeCount)];
            lock (stripe)
            {
                return stripe.Add(fileId);
            }
        }
    }
}
