using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace ByteBough.Core.Scanning;

/// <summary>What the fast-scan helper says about the drive index it read.</summary>
public enum DriveIndexStatus
{
    Ok,
    NotSupported,
    AccessDenied,
    Failed,
}

/// <summary>
/// The drive index as bytes, so the fast-scan helper (running as admin) can send it to ByteBough over a pipe.
/// Everything is little-endian:
/// <code>
/// Header  "BBIX" | int32 version (1) | byte status | uint64 root ID | int32 message length in chars (-1: none) | message (UTF-16)
/// Record  int32 byte length of the rest (more than 0) | uint64 file ID | uint64 parent ID | byte flags (1: folder)
///         | int64 length | int64 allocated size | uint32 attributes | uint32 reparse tag
///         | int64 last write, UTC ticks | int64 last access, UTC ticks | int32 name length in chars | name (UTF-16)
/// End     int32 0
/// </code>
/// </summary>
public static class DriveIndexStream
{
    /// <summary>More records than this is a broken or hostile stream, not a drive (NTFS holds about 4 billion at most, but no real drive is near this).</summary>
    public const int MaxRecords = 100_000_000;

    /// <summary>The longest name or message, in chars: Windows' longest path.</summary>
    public const int MaxChars = 32_767;

    internal const int Version = 1;
    internal const int HeaderBytes = 4 + 4 + 1 + 8 + 4;
    internal const int FixedRecordBytes = 8 + 8 + 1 + 8 + 8 + 4 + 4 + 8 + 8 + 4;
    internal const int MaxRecordBytes = FixedRecordBytes + (MaxChars * 2);
    internal static ReadOnlySpan<byte> Magic => "BBIX"u8;

    private const string CutShort = "The drive index ended early.";
    private const string NotAnIndex = "What came back isn't a drive index.";
    private const string Newer = "The drive index is from a newer version of ByteBough.";
    private const string Damaged = "The drive index has a damaged entry.";
    private const string TooMany = "The drive index lists more than 100 million items, which is more than ByteBough can hold.";

    /// <summary>
    /// Reads a whole drive index. Never throws for bad input: a damaged, cut-short or foreign stream gives
    /// <see cref="DriveIndexStatus.Failed"/> with a message. Cancelling throws <see cref="OperationCanceledException"/>.
    /// </summary>
    public static DriveIndexReadResult Read(Stream stream, string volumeRoot, CancellationToken ct) => Read(stream, volumeRoot, ct, MaxRecords);

    internal static DriveIndexReadResult Read(Stream stream, string volumeRoot, CancellationToken ct, int maxRecords)
    {
        ct.ThrowIfCancellationRequested();

        // Many small reads from a pipe would each be a call into Windows; reading through a buffer makes them cheap.
        var input = new BufferedStream(stream, 1 << 16);
        try
        {
            Span<byte> header = stackalloc byte[HeaderBytes];
            if (!TryReadExactly(input, header))
            {
                return Failed(CutShort);
            }

            if (!header[..4].SequenceEqual(Magic))
            {
                return Failed(NotAnIndex);
            }

            var version = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
            if (version != Version)
            {
                return Failed(version > Version ? Newer : NotAnIndex);
            }

            var status = (DriveIndexStatus)header[8];
            if (!Enum.IsDefined(status))
            {
                return Failed(NotAnIndex);
            }

            var rootId = BinaryPrimitives.ReadUInt64LittleEndian(header[9..]);
            var messageChars = BinaryPrimitives.ReadInt32LittleEndian(header[17..]);
            if (messageChars is < -1 or > MaxChars)
            {
                return Failed(NotAnIndex);
            }

            string? message = null;
            if (messageChars >= 0)
            {
                var bytes = new byte[messageChars * 2];
                if (!TryReadExactly(input, bytes))
                {
                    return Failed(CutShort);
                }

                message = new string(MemoryMarshal.Cast<byte, char>(bytes));
            }

            if (status != DriveIndexStatus.Ok)
            {
                return new DriveIndexReadResult(status, null, message);
            }

            // The records go straight into the index as they're read, so they're never held twice.
            var records = new RecordReader(input, maxRecords, ct);
            return new DriveIndexReadResult(DriveIndexStatus.Ok, new DriveIndex(volumeRoot, rootId, records.ReadAll()), message);
        }
        catch (BadIndexException e)
        {
            return Failed(e.Message);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // The pipe broke: the helper stopped or was stopped. If that's because the user cancelled, say so.
            ct.ThrowIfCancellationRequested();
            return Failed(CutShort);
        }
    }

    private static DriveIndexReadResult Failed(string message) => new(DriveIndexStatus.Failed, null, message);

    private static bool TryReadExactly(Stream input, Span<byte> buffer) =>
        input.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;

    /// <summary>A problem with the stream's contents, raised while the index is being built and turned into Failed.</summary>
    private sealed class BadIndexException(string message) : Exception(message);

    private sealed class RecordReader(Stream input, int maxRecords, CancellationToken ct)
    {
        // One buffer for every record, as big as the largest a valid stream can hold, so a record claiming
        // to be huge is refused before anything is allocated for it.
        private readonly byte[] _buffer = new byte[MaxRecordBytes];

        public IEnumerable<IndexRecord> ReadAll()
        {
            var count = 0;
            while (Next() is { } record)
            {
                if (++count > maxRecords)
                {
                    throw new BadIndexException(TooMany);
                }

                if ((count & 1023) == 0)
                {
                    ct.ThrowIfCancellationRequested();
                }

                yield return record;
            }
        }

        private IndexRecord? Next()
        {
            var lengthBytes = _buffer.AsSpan(0, 4);
            if (!TryReadExactly(input, lengthBytes))
            {
                throw new BadIndexException(CutShort);
            }

            var length = BinaryPrimitives.ReadInt32LittleEndian(lengthBytes);
            if (length == 0)
            {
                return null; // the end marker
            }

            if (length is < FixedRecordBytes or > MaxRecordBytes)
            {
                throw new BadIndexException(Damaged);
            }

            var bytes = _buffer.AsSpan(0, length);
            if (!TryReadExactly(input, bytes))
            {
                throw new BadIndexException(CutShort);
            }

            var nameChars = BinaryPrimitives.ReadInt32LittleEndian(bytes[57..]);
            var lastWrite = BinaryPrimitives.ReadInt64LittleEndian(bytes[41..]);
            var lastAccess = BinaryPrimitives.ReadInt64LittleEndian(bytes[49..]);
            if (nameChars is < 0 or > MaxChars || FixedRecordBytes + (nameChars * 2) != length || !IsTicks(lastWrite) || !IsTicks(lastAccess))
            {
                throw new BadIndexException(Damaged);
            }

            return new IndexRecord(
                FileId: BinaryPrimitives.ReadUInt64LittleEndian(bytes),
                ParentId: BinaryPrimitives.ReadUInt64LittleEndian(bytes[8..]),
                Name: new string(MemoryMarshal.Cast<byte, char>(bytes[FixedRecordBytes..])),
                IsFolder: (bytes[16] & 1) != 0,
                LogicalSize: BinaryPrimitives.ReadInt64LittleEndian(bytes[17..]),
                AllocatedSize: BinaryPrimitives.ReadInt64LittleEndian(bytes[25..]),
                Attributes: (FileAttributes)BinaryPrimitives.ReadUInt32LittleEndian(bytes[33..]),
                ReparseTag: BinaryPrimitives.ReadUInt32LittleEndian(bytes[37..]),
                LastWriteUtc: new DateTime(lastWrite, DateTimeKind.Utc),
                LastAccessUtc: new DateTime(lastAccess, DateTimeKind.Utc));
        }

        private static bool IsTicks(long ticks) => ticks >= 0 && ticks <= DateTime.MaxValue.Ticks;
    }
}

/// <summary>What <see cref="DriveIndexStream.Read(Stream, string, CancellationToken)"/> found: the index, or why there isn't one.</summary>
public sealed record DriveIndexReadResult(DriveIndexStatus Status, DriveIndex? Index, string? Message);

/// <summary>Writes a drive index in <see cref="DriveIndexStream"/>'s format. The caller owns (and disposes) the stream.</summary>
public sealed class DriveIndexWriter(Stream stream)
{
    private readonly BufferedStream _output = new(stream, 1 << 16);
    private readonly byte[] _record = new byte[4 + DriveIndexStream.MaxRecordBytes];

    /// <summary>Starts the stream. Sent at once, so a failure status reaches ByteBough without waiting for records.</summary>
    public void WriteHeader(DriveIndexStatus status, ulong rootId, string? message)
    {
        if (message is { Length: > DriveIndexStream.MaxChars })
        {
            message = message[..DriveIndexStream.MaxChars];
        }

        Span<byte> header = stackalloc byte[DriveIndexStream.HeaderBytes];
        DriveIndexStream.Magic.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], DriveIndexStream.Version);
        header[8] = (byte)status;
        BinaryPrimitives.WriteUInt64LittleEndian(header[9..], rootId);
        BinaryPrimitives.WriteInt32LittleEndian(header[17..], message?.Length ?? -1);
        _output.Write(header);
        if (message is not null)
        {
            _output.Write(MemoryMarshal.AsBytes(message.AsSpan()));
        }

        _output.Flush();
    }

    public void Write(in IndexRecord record)
    {
        if (record.Name.Length > DriveIndexStream.MaxChars)
        {
            throw new ArgumentException($"A name can be at most {DriveIndexStream.MaxChars} characters.", nameof(record));
        }

        var length = DriveIndexStream.FixedRecordBytes + (record.Name.Length * 2);
        var span = _record.AsSpan(0, 4 + length);
        BinaryPrimitives.WriteInt32LittleEndian(span, length);
        var bytes = span[4..];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, record.FileId);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes[8..], record.ParentId);
        bytes[16] = record.IsFolder ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteInt64LittleEndian(bytes[17..], record.LogicalSize);
        BinaryPrimitives.WriteInt64LittleEndian(bytes[25..], record.AllocatedSize);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[33..], (uint)record.Attributes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[37..], record.ReparseTag);
        BinaryPrimitives.WriteInt64LittleEndian(bytes[41..], record.LastWriteUtc.Ticks);
        BinaryPrimitives.WriteInt64LittleEndian(bytes[49..], record.LastAccessUtc.Ticks);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[57..], record.Name.Length);
        MemoryMarshal.AsBytes(record.Name.AsSpan()).CopyTo(bytes[DriveIndexStream.FixedRecordBytes..]);
        _output.Write(span);
    }

    /// <summary>Writes the end marker and sends what's buffered.</summary>
    public void Finish()
    {
        Span<byte> end = stackalloc byte[4];
        end.Clear();
        _output.Write(end);
        _output.Flush();
    }
}
