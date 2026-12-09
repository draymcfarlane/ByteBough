using System.Buffers.Binary;
using System.Runtime.InteropServices;
using ByteBough.Core.Scanning;

namespace ByteBough.Windows.Scanning;

/// <summary>
/// Turns NTFS file records (the entries of a drive's Master File Table) into drive index records: one per long name.
/// </summary>
/// <remarks>
/// <para>
/// A file record is a header followed by attributes: <c>$STANDARD_INFORMATION</c> (times and attributes), one
/// <c>$FILE_NAME</c> per name (each holding its parent folder's file ID), <c>$DATA</c> (the contents, or a list of
/// where on the drive they are), <c>$REPARSE_POINT</c> and others. A file with many names or a badly fragmented
/// <c>$DATA</c> overflows into extension records that point back at its base record. Those files wait until
/// <see cref="Finish"/>; every other file is sent on as soon as its record is read.
/// </para>
/// <para>Sizes, times and attributes follow what the standard scan reads from folder listings.</para>
/// </remarks>
internal sealed class MftParser(Action<IndexRecord> emit)
{
    private const uint FileSignature = 0x454C4946; // "FILE"
    private const int StrideBytes = 512;           // NTFS protects each 512-byte stretch of a record
    private const ulong NumberMask = 0x0000_FFFF_FFFF_FFFF; // a file ID is a 48-bit record number and a 16-bit sequence
    private const uint RootRecord = 5;
    private const uint ExtendRecord = 11;    // $Extend, a folder of more NTFS bookkeeping ($UsnJrnl, $Quota...)
    private const uint FirstOrdinaryRecord = 16; // 0-15 are NTFS's own files ($MFT, $LogFile, $Bitmap...)

    private const uint StandardInformation = 0x10;
    private const uint AttributeList = 0x20;
    private const uint FileName = 0x30;
    private const uint Data = 0x80;
    private const uint ReparsePoint = 0xC0;
    private const uint EndMarker = 0xFFFFFFFF;

    private const ushort CompressedOrSparse = 0x0001 | 0x8000;
    private const byte DosNameOnly = 2;
    private const uint UnknownTag = 0; // a reparse point whose data wasn't read: the walker counts it as unreadable
    private const uint CompactedTag = 0x80000017; // IO_REPARSE_TAG_WOF: "compact /exe" and CompactOS

    // NTFS stores "has extended attributes" in this bit; Windows reuses the value for a cloud file's "recall on open".
    private const FileAttributes ExtendedAttributesBit = (FileAttributes)0x40000;

    private readonly FilePart _part = new();
    private readonly Dictionary<uint, Waiting> _waiting = [];

    /// <summary>Reads one record (fixing up its protected bytes in place). Unused or damaged records are skipped.</summary>
    public void Add(Span<byte> record, uint recordNumber)
    {
        if (!TryFixUp(record))
        {
            return;
        }

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(record[22..]);
        if ((flags & 1) == 0)
        {
            return; // free
        }

        _part.Clear();
        if (!TryReadAttributes(record, _part))
        {
            return;
        }

        var baseRecord = BinaryPrimitives.ReadUInt64LittleEndian(record[32..]);
        if (baseRecord == 0)
        {
            _part.Sequence = BinaryPrimitives.ReadUInt16LittleEndian(record[16..]);
            _part.IsFolder = (flags & 2) != 0;
            if (_part.HasAttributeList)
            {
                WaitingFor(recordNumber).Base = _part.Copy();
            }
            else
            {
                Emit(recordNumber, _part);
            }
        }
        else
        {
            WaitingFor((uint)(baseRecord & NumberMask)).Extensions.Add(((ushort)(baseRecord >> 48), _part.Copy()));
        }
    }

    /// <summary>Sends the files whose attributes were spread over several records.</summary>
    public void Finish()
    {
        foreach (var (number, waiting) in _waiting)
        {
            if (waiting.Base is not { } file)
            {
                continue; // extension records of a file that's gone
            }

            foreach (var (sequence, extension) in waiting.Extensions)
            {
                if (sequence == file.Sequence)
                {
                    file.Take(extension); // a different sequence means the record belonged to an earlier, deleted file
                }
            }

            Emit(number, file);
        }

        _waiting.Clear();
    }

    /// <summary>
    /// Decodes a "mapping pairs" list: where an attribute's clusters are on the drive, as (first cluster, count)
    /// runs. Each run's start is relative to the previous one; a run with no start is a hole (sparse), shown as -1.
    /// </summary>
    internal static List<(long Lcn, long Clusters)> DataRuns(ReadOnlySpan<byte> runs)
    {
        var list = new List<(long, long)>();
        long lcn = 0;
        var at = 0;
        while (at < runs.Length && runs[at] != 0)
        {
            int lengthBytes = runs[at] & 0x0F, offsetBytes = runs[at] >> 4;
            at++;
            if (lengthBytes is 0 or > 8 || offsetBytes > 8 || at + lengthBytes + offsetBytes > runs.Length)
            {
                throw new InvalidDataException("A list of where a file's data is on the drive is damaged.");
            }

            var clusters = ReadNumber(runs.Slice(at, lengthBytes), signed: false);
            at += lengthBytes;
            if (offsetBytes == 0)
            {
                list.Add((-1, clusters));
                continue;
            }

            lcn += ReadNumber(runs.Slice(at, offsetBytes), signed: true);
            at += offsetBytes;
            list.Add((lcn, clusters));
        }

        return list;
    }

    /// <summary>
    /// Checks and undoes NTFS's protection of a record: the last two bytes of each 512-byte stretch hold a check
    /// number, and the real bytes are kept in the record's update sequence array. A mismatch is a half-written record.
    /// </summary>
    internal static bool TryFixUp(Span<byte> record)
    {
        if (record.Length < 48 || BinaryPrimitives.ReadUInt32LittleEndian(record) != FileSignature)
        {
            return false;
        }

        int arrayOffset = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        int arrayCount = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        if (arrayCount < 2 || arrayOffset + (arrayCount * 2) > record.Length || (arrayCount - 1) * StrideBytes > record.Length)
        {
            return false;
        }

        var check = BinaryPrimitives.ReadUInt16LittleEndian(record[arrayOffset..]);
        for (var i = 1; i < arrayCount; i++)
        {
            var end = record.Slice((i * StrideBytes) - 2, 2);
            if (BinaryPrimitives.ReadUInt16LittleEndian(end) != check)
            {
                return false;
            }

            record.Slice(arrayOffset + (i * 2), 2).CopyTo(end);
        }

        return true;
    }

    private void Emit(uint number, FilePart file)
    {
        if (number < FirstOrdinaryRecord && number != RootRecord)
        {
            return;
        }

        var fileId = ((ulong)file.Sequence << 48) | number;
        var attributes = file.Attributes;
        if (!attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            attributes &= ~ExtendedAttributesBit;
        }

        if (file.IsFolder)
        {
            attributes |= FileAttributes.Directory;
        }

        if (attributes == 0)
        {
            attributes = FileAttributes.Normal; // what Windows reports for a file with no attributes set
        }

        var tag = attributes.HasFlag(FileAttributes.ReparsePoint) ? file.ReparseTag ?? UnknownTag : 0;
        var allocated = file.Allocated;
        if (tag == CompactedTag)
        {
            // Windows' overlay filter shows a compacted file as an ordinary one taking the room of its compressed stream.
            attributes &= ~(FileAttributes.ReparsePoint | FileAttributes.SparseFile);
            tag = 0;
            allocated += file.CompactedAllocated ?? 0;
        }

        var logical = file.IsFolder ? 0 : file.Logical;
        if (file.IsFolder)
        {
            allocated = 0;
        }

        var written = Win32DirectoryReader.FromFileTime(file.LastWrite);
        var accessed = Win32DirectoryReader.FromFileTime(file.LastAccess);
        foreach (var (parent, name) in file.Names)
        {
            if ((parent & NumberMask) == ExtendRecord || parent == fileId)
            {
                continue; // inside $Extend, or the top folder's own "." entry
            }

            emit(new IndexRecord(fileId, parent, name, file.IsFolder, logical, allocated, attributes, tag, written, accessed));
        }
    }

    private Waiting WaitingFor(uint number)
    {
        if (!_waiting.TryGetValue(number, out var waiting))
        {
            _waiting[number] = waiting = new Waiting();
        }

        return waiting;
    }

    /// <summary>Walks the attributes up to the end marker. False if any of them runs off the record.</summary>
    private static bool TryReadAttributes(ReadOnlySpan<byte> record, FilePart part)
    {
        var limit = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(record[24..]), (uint)record.Length);
        int at = BinaryPrimitives.ReadUInt16LittleEndian(record[20..]);
        while (true)
        {
            if (at + 4 > limit)
            {
                return false;
            }

            var type = BinaryPrimitives.ReadUInt32LittleEndian(record[at..]);
            if (type == EndMarker)
            {
                return true;
            }

            if (at + 16 > limit)
            {
                return false;
            }

            var length = BinaryPrimitives.ReadUInt32LittleEndian(record[(at + 4)..]);
            if (length < 16 || length > limit - at || !TryReadAttribute(type, record.Slice(at, (int)length), part))
            {
                return false;
            }

            at += (int)length;
        }
    }

    private static bool TryReadAttribute(uint type, ReadOnlySpan<byte> attribute, FilePart part)
    {
        var nonResident = attribute[8] != 0;
        int nameChars = attribute[9];
        int nameOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[10..]);
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(attribute[12..]);
        if (nameOffset + (nameChars * 2) > attribute.Length)
        {
            return false;
        }

        var name = MemoryMarshal.Cast<byte, char>(attribute.Slice(nameOffset, nameChars * 2));

        ReadOnlySpan<byte> value = default;
        long lowestVcn = 0, size = 0, allocated = 0;
        if (nonResident)
        {
            var packed = (flags & CompressedOrSparse) != 0;
            if (attribute.Length < (packed ? 72 : 64))
            {
                return false;
            }

            lowestVcn = BinaryPrimitives.ReadInt64LittleEndian(attribute[16..]);
            size = BinaryPrimitives.ReadInt64LittleEndian(attribute[48..]);
            // A compressed or sparse stream reserves room it doesn't use; TotalAllocated is what it really takes.
            allocated = BinaryPrimitives.ReadInt64LittleEndian(attribute[(packed ? 64 : 40)..]);
        }
        else
        {
            var valueLength = BinaryPrimitives.ReadUInt32LittleEndian(attribute[16..]);
            int valueOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[20..]);
            if (valueOffset > attribute.Length || valueLength > attribute.Length - valueOffset)
            {
                return false;
            }

            value = attribute.Slice(valueOffset, (int)valueLength);
            size = value.Length;
            allocated = (value.Length + 7) & ~7; // what NTFS reports for data kept inside the record
        }

        switch (type)
        {
            case StandardInformation when !nonResident:
                if (value.Length < 36)
                {
                    return false;
                }

                part.LastWrite = BinaryPrimitives.ReadInt64LittleEndian(value[8..]);
                part.LastAccess = BinaryPrimitives.ReadInt64LittleEndian(value[24..]);
                part.Attributes = (FileAttributes)BinaryPrimitives.ReadUInt32LittleEndian(value[32..]);
                break;

            case AttributeList:
                part.HasAttributeList = true;
                break;

            case FileName when !nonResident:
                if (value.Length < 66 || 66 + (value[64] * 2) > value.Length)
                {
                    return false;
                }

                if (value[65] != DosNameOnly)
                {
                    var fileName = MemoryMarshal.Cast<byte, char>(value.Slice(66, value[64] * 2));
                    part.Names.Add((BinaryPrimitives.ReadUInt64LittleEndian(value), new string(fileName)));
                }

                break;

            case Data when lowestVcn == 0:
                if (nameChars == 0)
                {
                    part.HasData = true;
                    part.Logical = size;
                    part.Allocated = allocated;
                }
                else if (name.SequenceEqual("WofCompressedData"))
                {
                    part.CompactedAllocated = allocated;
                }

                break;

            case ReparsePoint:
                // Data stored elsewhere on the drive isn't fetched, so it could be a junction or a OneDrive folder.
                part.ReparseTag = !nonResident && value.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(value) : UnknownTag;
                break;
        }

        return true;
    }

    /// <summary>A little-endian number of 1-8 bytes; a signed one takes its sign from the top bit of its last byte.</summary>
    private static long ReadNumber(ReadOnlySpan<byte> bytes, bool signed)
    {
        long value = 0;
        for (var i = bytes.Length - 1; i >= 0; i--)
        {
            value = (value << 8) | bytes[i];
        }

        var unused = 64 - (bytes.Length * 8);
        return signed && unused > 0 ? (value << unused) >> unused : value;
    }

    /// <summary>What one record (or several, joined) says about a file.</summary>
    private sealed class FilePart
    {
        public List<(ulong Parent, string Name)> Names { get; private set; } = [];

        public ushort Sequence { get; set; }

        public bool IsFolder { get; set; }

        public bool HasAttributeList { get; set; }

        public long LastWrite { get; set; }

        public long LastAccess { get; set; }

        public FileAttributes Attributes { get; set; }

        public bool HasData { get; set; }

        public long Logical { get; set; }

        public long Allocated { get; set; }

        public long? CompactedAllocated { get; set; }

        public uint? ReparseTag { get; set; }

        public void Clear()
        {
            Names.Clear();
            Sequence = 0;
            IsFolder = HasAttributeList = HasData = false;
            LastWrite = LastAccess = Logical = Allocated = 0;
            Attributes = 0;
            CompactedAllocated = null;
            ReparseTag = null;
        }

        public FilePart Copy()
        {
            var copy = (FilePart)MemberwiseClone();
            copy.Names = [.. Names];
            return copy;
        }

        /// <summary>Adds what an extension record holds: more names, and the data or reparse point if they were there.</summary>
        public void Take(FilePart extension)
        {
            Names.AddRange(extension.Names);
            if (!HasData && extension.HasData)
            {
                HasData = true;
                Logical = extension.Logical;
                Allocated = extension.Allocated;
            }

            CompactedAllocated ??= extension.CompactedAllocated;
            ReparseTag ??= extension.ReparseTag;
        }
    }

    private sealed class Waiting
    {
        public FilePart? Base { get; set; }

        public List<(ushort Sequence, FilePart Part)> Extensions { get; } = [];
    }
}
