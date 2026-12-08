using System.Buffers.Binary;
using System.Text;

namespace ByteBough.Windows.Tests.Scanning;

/// <summary>
/// Builds one NTFS file record (an entry of the Master File Table) byte by byte, the way NTFS lays it out on disk,
/// so the MFT parser can be tested without admin rights or a real drive.
/// </summary>
/// <remarks>
/// A record is a header, then attributes one after another, then 0xFFFFFFFF. Before writing, NTFS copies the last two
/// bytes of every 512-byte stretch into the "update sequence array" and puts a check number there instead, so a
/// half-written record can be spotted. <see cref="Build"/> does the same.
/// </remarks>
internal sealed class FakeMftRecord(uint number, ushort sequence = 1, bool folder = false, bool inUse = true, ulong baseRecord = 0)
{
    public const ushort CheckNumber = 0x0042;
    private const int FirstAttributeOffset = 56;
    private readonly List<byte[]> _attributes = [];

    public static ulong Id(uint number, ushort sequence) => ((ulong)sequence << 48) | number;

    public ulong FileId => Id(number, sequence);

    public uint Number => number;

    /// <summary>$STANDARD_INFORMATION: times and attributes.</summary>
    public FakeMftRecord Standard(FileAttributes attributes = FileAttributes.Archive, DateTime? written = null, DateTime? accessed = null)
    {
        var value = new byte[72];
        BinaryPrimitives.WriteInt64LittleEndian(value.AsSpan(8), (written ?? new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc)).ToFileTimeUtc());
        BinaryPrimitives.WriteInt64LittleEndian(value.AsSpan(24), (accessed ?? new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc)).ToFileTimeUtc());
        BinaryPrimitives.WriteUInt32LittleEndian(value.AsSpan(32), (uint)attributes);
        _attributes.Add(Resident(0x10, value));
        return this;
    }

    /// <summary>$FILE_NAME. <paramref name="space"/>: 0 POSIX, 1 Win32 (long), 2 DOS (8.3), 3 both.</summary>
    public FakeMftRecord Name(ulong parent, string name, byte space = 1)
    {
        var value = new byte[66 + (name.Length * 2)];
        BinaryPrimitives.WriteUInt64LittleEndian(value, parent);
        value[64] = (byte)name.Length;
        value[65] = space;
        Encoding.Unicode.GetBytes(name).CopyTo(value, 66);
        _attributes.Add(Resident(0x30, value));
        return this;
    }

    /// <summary>$DATA small enough to live inside the record.</summary>
    public FakeMftRecord ResidentData(int length, string? stream = null)
    {
        _attributes.Add(Resident(0x80, new byte[length], stream));
        return this;
    }

    /// <summary>$DATA stored in clusters elsewhere on the drive, described by <paramref name="runs"/>.</summary>
    public FakeMftRecord NonResidentData(long size, long allocated, long? totalAllocated = null, ushort flags = 0,
        string? stream = null, long lowestVcn = 0, byte[]? runs = null)
    {
        _attributes.Add(NonResident(0x80, size, allocated, totalAllocated, flags, stream, lowestVcn, runs ?? [0x11, 0x01, 0x40, 0x00]));
        return this;
    }

    /// <summary>$REPARSE_POINT, inside the record or (when large) elsewhere.</summary>
    public FakeMftRecord Reparse(uint tag, bool resident = true)
    {
        if (resident)
        {
            var value = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(value, tag);
            _attributes.Add(Resident(0xC0, value));
        }
        else
        {
            _attributes.Add(NonResident(0xC0, 4096, 4096, null, 0, null, 0, [0x11, 0x01, 0x40, 0x00]));
        }

        return this;
    }

    /// <summary>$ATTRIBUTE_LIST: says some of this file's attributes are in other records.</summary>
    public FakeMftRecord AttributeList()
    {
        _attributes.Add(Resident(0x20, new byte[32]));
        return this;
    }

    /// <summary>$EA: the file has extended attributes.</summary>
    public FakeMftRecord ExtendedAttributes()
    {
        _attributes.Add(Resident(0xE0, new byte[16]));
        return this;
    }

    /// <summary>Adds raw bytes as the next attribute, to make a damaged record.</summary>
    public FakeMftRecord Raw(byte[] attribute)
    {
        _attributes.Add(attribute);
        return this;
    }

    public byte[] Build(int size = 1024)
    {
        var record = new byte[size];
        var usaCount = (size / 512) + 1;
        "FILE"u8.CopyTo(record);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), 48);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(6), (ushort)usaCount);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(16), sequence);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(18), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(20), FirstAttributeOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(22), (ushort)((inUse ? 1 : 0) | (folder ? 2 : 0)));
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(28), (uint)size);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(32), baseRecord);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(44), number);

        var offset = FirstAttributeOffset;
        foreach (var attribute in _attributes)
        {
            attribute.CopyTo(record, offset);
            offset += attribute.Length;
        }

        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(offset), 0xFFFFFFFF);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(24), (uint)(offset + 8));

        // Protect it: each 512-byte stretch ends with the check number; the real bytes go into the array.
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(48), CheckNumber);
        for (var i = 1; i < usaCount; i++)
        {
            var end = (i * 512) - 2;
            record.AsSpan(end, 2).CopyTo(record.AsSpan(48 + (i * 2)));
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(end), CheckNumber);
        }

        return record;
    }

    private static byte[] Resident(uint type, byte[] value, string? name = null)
    {
        var nameBytes = name is null ? [] : Encoding.Unicode.GetBytes(name);
        var valueOffset = Align(24 + nameBytes.Length);
        var attribute = new byte[Align(valueOffset + value.Length)];
        BinaryPrimitives.WriteUInt32LittleEndian(attribute, type);
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(4), (uint)attribute.Length);
        attribute[9] = (byte)(name?.Length ?? 0);
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(10), 24);
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(16), (uint)value.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(20), (ushort)valueOffset);
        nameBytes.CopyTo(attribute, 24);
        value.CopyTo(attribute, valueOffset);
        return attribute;
    }

    private static byte[] NonResident(uint type, long size, long allocated, long? totalAllocated, ushort flags, string? name,
        long lowestVcn, byte[] runs)
    {
        var headerLength = totalAllocated is null ? 64 : 72;
        var nameBytes = name is null ? [] : Encoding.Unicode.GetBytes(name);
        var runsOffset = Align(headerLength + nameBytes.Length);
        var attribute = new byte[Align(runsOffset + runs.Length + 1)];
        BinaryPrimitives.WriteUInt32LittleEndian(attribute, type);
        BinaryPrimitives.WriteUInt32LittleEndian(attribute.AsSpan(4), (uint)attribute.Length);
        attribute[8] = 1;
        attribute[9] = (byte)(name?.Length ?? 0);
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(10), (ushort)headerLength);
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(12), flags);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(16), lowestVcn);
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(32), (ushort)runsOffset);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(40), allocated);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(48), size);
        BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(56), size);
        if (totalAllocated is { } total)
        {
            BinaryPrimitives.WriteInt64LittleEndian(attribute.AsSpan(64), total);
        }

        nameBytes.CopyTo(attribute, headerLength);
        runs.CopyTo(attribute, runsOffset);
        return attribute;
    }

    private static int Align(int value) => (value + 7) & ~7;
}
