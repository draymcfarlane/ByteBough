using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Scans;

/// <summary>What a saved results file says about its scan.</summary>
public sealed record ScanResultHeader(int FormatVersion, string RootPath, DateTime ScannedUtc, long? ExpectedBytes, ScanOutcome Outcome)
{
    /// <summary>
    /// The header for saving a finished scan, dated when the scan finished, so saving it again after a clean-up
    /// keeps its date. Call only once <see cref="ScanSession.Completion"/> has finished.
    /// </summary>
    public static ScanResultHeader For(ScanSession session) =>
        new(ScanResultFile.CurrentVersion, session.Request.RootPath, session.ScannedUtc ?? DateTime.UtcNow,
            session.Request.ExpectedBytes, session.Completion.Result);
}

/// <summary>
/// Saves a whole scan tree to a <c>.bbscan</c> file and reads it back.
/// </summary>
/// <remarks>
/// Layout: the 6 bytes "BBSCAN" and a 4-byte format version, uncompressed so <see cref="HasOurHeader"/> can check
/// them cheaply. Then a Brotli-compressed block: the header fields, every node depth-first (a node, then its
/// children), and an end marker that proves nothing was cut off. A drive can be a million nodes, deep enough to
/// overflow the call stack, so both directions walk the tree with their own stack instead of recursion.
/// Labels aren't saved: a reopened scan is labeled again with today's rules.
/// </remarks>
public static class ScanResultFile
{
    /// <summary>
    /// Version 3 keeps folders the user chose never to scan. Version 2 added each item's last-opened date. Older
    /// files still open (version 1: last opened = last changed).
    /// </summary>
    public const int CurrentVersion = 3;

    private const uint EndMarker = 0x444E4542; // "BEND"
    private const byte CouldNotReadFlag = 1;
    private const byte NotScannedFlag = 2; // version 3 and later
    private const int BufferSize = 1 << 16;

    private static ReadOnlySpan<byte> Magic => "BBSCAN"u8;

    public static void Write(Stream stream, ScanResultHeader header, ScanNode root) =>
        Write(stream, header, root, CurrentVersion);

    /// <summary>Writes an older format too, so tests can check that old files still open.</summary>
    internal static void Write(Stream stream, ScanResultHeader header, ScanNode root, int formatVersion)
    {
        Span<byte> start = stackalloc byte[10];
        Magic.CopyTo(start);
        BinaryPrimitives.WriteInt32LittleEndian(start[6..], formatVersion);
        stream.Write(start);

        using var brotli = new BrotliStream(stream, CompressionLevel.Fastest, leaveOpen: true);
        using var buffered = new BufferedStream(brotli, BufferSize);
        using var writer = new BinaryWriter(buffered, Encoding.UTF8, leaveOpen: true);

        writer.Write(header.RootPath);
        writer.Write(header.ScannedUtc.Ticks);
        writer.Write(header.ExpectedBytes.HasValue);
        writer.Write(header.ExpectedBytes ?? 0);
        writer.Write((byte)header.Outcome);

        var pending = new Stack<ScanNode>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            var children = node.Children;
            writer.Write(node.Name);
            writer.Write((byte)node.Kind);
            var flags = node.CouldNotRead ? CouldNotReadFlag : (byte)0;
            if (formatVersion >= 3 && node.NotScanned)
            {
                flags |= NotScannedFlag;
            }

            writer.Write(flags);
            writer.Write((int)node.Attributes);
            writer.Write(node.LastWriteUtc.Ticks);
            if (formatVersion >= 2)
            {
                writer.Write(node.LastAccessUtc.Ticks);
            }

            writer.Write7BitEncodedInt64(node.SizeOnDisk);
            writer.Write7BitEncodedInt64(node.LogicalSize);
            writer.Write7BitEncodedInt64(node.FileCount);
            writer.Write7BitEncodedInt64(node.FolderCount);
            writer.Write7BitEncodedInt(children.Count);

            // Pushed last to first, so the first child comes off the stack (and goes into the file) next.
            for (var i = children.Count - 1; i >= 0; i--)
            {
                pending.Push(children[i]);
            }
        }

        writer.Write(EndMarker);
    }

    /// <summary>Reads a file written by <see cref="Write"/>.</summary>
    /// <exception cref="InvalidDataException">Not a ByteBough scan file, saved by a newer version, or cut off.</exception>
    public static (ScanResultHeader Header, ScanNode Root) Read(Stream stream)
    {
        try
        {
            Span<byte> start = stackalloc byte[10];
            stream.ReadExactly(start);
            if (!start[..6].SequenceEqual(Magic))
            {
                throw new InvalidDataException("This isn't a ByteBough scan file.");
            }

            var version = BinaryPrimitives.ReadInt32LittleEndian(start[6..]);
            if (version > CurrentVersion)
            {
                throw new InvalidDataException("This scan file was saved by a newer version of ByteBough.");
            }

            if (version < 1)
            {
                throw new InvalidDataException("This scan file is damaged.");
            }

            using var brotli = new BrotliStream(stream, CompressionMode.Decompress, leaveOpen: true);
            using var buffered = new BufferedStream(brotli, BufferSize);
            using var reader = new BinaryReader(buffered, Encoding.UTF8, leaveOpen: true);

            var rootPath = reader.ReadString();
            var scannedUtc = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
            var hasExpected = reader.ReadBoolean();
            var expected = reader.ReadInt64();
            var outcome = (ScanOutcome)reader.ReadByte();
            if (!Enum.IsDefined(outcome))
            {
                throw new InvalidDataException("This scan file is damaged.");
            }

            var header = new ScanResultHeader(version, rootPath, scannedUtc, hasExpected ? expected : null, outcome);
            var root = ReadNode(reader, version, parent: null, out var rootChildCount);

            // Each open folder: how many children the file says it has, and those read so far.
            var open = new Stack<OpenFolder>();
            if (rootChildCount > 0)
            {
                open.Push(new OpenFolder(root, rootChildCount));
            }

            while (open.TryPeek(out var folder))
            {
                var child = ReadNode(reader, version, folder.Node, out var childCount);
                folder.Children.Add(child);
                if (folder.Children.Count == folder.Expected)
                {
                    folder.Node.PublishChildren([.. folder.Children]);
                    open.Pop();
                }

                if (childCount > 0)
                {
                    open.Push(new OpenFolder(child, childCount));
                }
            }

            if (reader.ReadUInt32() != EndMarker)
            {
                throw new InvalidDataException("This scan file is damaged.");
            }

            return (header, root);
        }
        catch (Exception e) when (e is EndOfStreamException or FormatException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException("This scan file is damaged or incomplete.", e);
        }
    }

    /// <summary>True when the stream starts with "BBSCAN". Reads from the current position.</summary>
    public static bool HasOurHeader(Stream stream)
    {
        Span<byte> start = stackalloc byte[6];
        return stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.SequenceEqual(Magic);
    }

    private static ScanNode ReadNode(BinaryReader reader, int version, ScanNode? parent, out int childCount)
    {
        var name = reader.ReadString();
        var kind = (NodeKind)reader.ReadByte();
        var flags = reader.ReadByte();
        var attributes = (FileAttributes)reader.ReadInt32();
        var lastWriteUtc = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
        var lastAccessUtc = version >= 2 ? new DateTime(reader.ReadInt64(), DateTimeKind.Utc) : lastWriteUtc;
        var sizeOnDisk = reader.Read7BitEncodedInt64();
        var logicalSize = reader.Read7BitEncodedInt64();
        var files = reader.Read7BitEncodedInt64();
        var folders = reader.Read7BitEncodedInt64();
        childCount = reader.Read7BitEncodedInt();

        if (!Enum.IsDefined(kind) || sizeOnDisk < 0 || logicalSize < 0 || files < 0 || folders < 0 || childCount < 0
            || (childCount > 0 && kind != NodeKind.Folder))
        {
            throw new InvalidDataException("This scan file is damaged.");
        }

        var node = new ScanNode(name, parent, kind, attributes, lastWriteUtc, lastAccessUtc)
        {
            CouldNotRead = (flags & CouldNotReadFlag) != 0,
            NotScanned = version >= 3 && (flags & NotScannedFlag) != 0,
        };
        node.SetOwnSize(sizeOnDisk, logicalSize);
        node.SetCounts(files, folders);

        // Not saved: worked out again from the folders that weren't scanned or couldn't be read.
        if (node.NotScanned)
        {
            node.MarkAncestorsHoldNotScanned();
        }

        if (node.CouldNotRead)
        {
            node.MarkAncestorsHoldUnreadable();
        }

        return node;
    }

    private sealed class OpenFolder(ScanNode node, int expected)
    {
        public ScanNode Node { get; } = node;

        public int Expected { get; } = expected;

        // Grows as children are read, so a damaged count can't make it allocate a huge array up front.
        public List<ScanNode> Children { get; } = new(Math.Min(expected, 1024));
    }
}
