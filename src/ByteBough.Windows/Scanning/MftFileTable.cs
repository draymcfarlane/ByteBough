using System.Buffers.Binary;
using System.Runtime.InteropServices;
using ByteBough.Core.Scanning;

namespace ByteBough.Windows.Scanning;

/// <summary>An NTFS drive's layout, from <c>FSCTL_GET_NTFS_VOLUME_DATA</c>.</summary>
/// <param name="MftStartLcn">The cluster where the Master File Table starts (its record 0, which describes the rest).</param>
/// <param name="MftValidDataLength">How many bytes of the table are in use; records past this are never read.</param>
internal readonly record struct NtfsGeometry(int BytesPerCluster, int BytesPerRecord, long MftStartLcn, long MftValidDataLength);

/// <summary>Reads raw bytes from a drive. Offsets and lengths are whole clusters, and so whole sectors.</summary>
internal interface IVolumeReader
{
    void Read(long offset, Span<byte> buffer);
}

/// <summary>
/// Reads a drive's whole Master File Table straight off the disk, in large sequential chunks, and hands each record
/// to <see cref="MftParser"/>.
/// </summary>
/// <remarks>
/// The table is itself a file (record 0, <c>$MFT</c>), so it can be fragmented: record 0's <c>$DATA</c> lists the
/// runs of clusters it occupies. Reading those runs in order gives the records in order: record N is at byte
/// N x record size. With clusters smaller than a record, a record can be split across two runs.
/// </remarks>
internal sealed class MftFileTable
{
    private const int ChunkBytes = 4 << 20;
    private const int Alignment = 4096; // reads bypass Windows' cache, so buffers must be sector-aligned
    private const uint RootRecord = 5;

    private readonly IVolumeReader _volume;
    private readonly NtfsGeometry _geometry;
    private readonly List<(long Lcn, long Clusters)> _runs;

    private MftFileTable(IVolumeReader volume, NtfsGeometry geometry, List<(long Lcn, long Clusters)> runs)
    {
        _volume = volume;
        _geometry = geometry;
        _runs = runs;
        RootId = ReadRootId();
    }

    /// <summary>The file ID of the drive's top folder (record 5).</summary>
    public ulong RootId { get; }

    /// <summary>Reads record 0 to find where the rest of the table is.</summary>
    /// <exception cref="InvalidDataException">The drive has no readable file table, or it's too fragmented to describe in one record.</exception>
    public static MftFileTable Open(IVolumeReader volume, NtfsGeometry geometry)
    {
        var (cluster, record) = (geometry.BytesPerCluster, geometry.BytesPerRecord);
        if (!IsPowerOfTwo(cluster, 512) || !IsPowerOfTwo(record, 512) || record > ChunkBytes || cluster > ChunkBytes
            || geometry.MftStartLcn <= 0 || geometry.MftValidDataLength < (RootRecord + 1) * record)
        {
            throw new InvalidDataException("The drive's layout doesn't look like NTFS.");
        }

        using var first = AlignedBuffer.Allocate(RoundUp(record, cluster));
        volume.Read(geometry.MftStartLcn * cluster, first.Span);
        var record0 = first.Span[..record];
        if (!MftParser.TryFixUp(record0) || FindTableRuns(record0) is not { } runs)
        {
            throw new InvalidDataException("The drive's file table couldn't be read.");
        }

        // Record 0 normally lists every run. If the table is so fragmented that some runs overflowed into other
        // records, they don't add up to the table's length, and the drive gets a standard scan instead.
        if (runs.Count == 0 || runs[0].Lcn != geometry.MftStartLcn || runs.Sum(r => r.Clusters) * cluster < geometry.MftValidDataLength)
        {
            throw new InvalidDataException("The drive's file table is too fragmented to read.");
        }

        return new MftFileTable(volume, geometry, runs);
    }

    /// <summary>Reads every record in use and sends each file's names to <paramref name="emit"/>.</summary>
    public void ReadAll(Action<IndexRecord> emit, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (cluster, recordSize) = (_geometry.BytesPerCluster, _geometry.BytesPerRecord);
        var recordCount = _geometry.MftValidDataLength / recordSize;
        var parser = new MftParser(emit);
        var carry = new byte[recordSize]; // the start of a record split between two runs
        var carried = 0;
        long next = 0;     // the next record number
        long tableBytes = 0;

        using var buffer = AlignedBuffer.Allocate(ChunkBytes);
        foreach (var (lcn, clusters) in _runs)
        {
            var runBytes = clusters * cluster;
            for (long done = 0; done < runBytes && next < recordCount;)
            {
                ct.ThrowIfCancellationRequested();
                var stillNeeded = RoundUp((recordCount * recordSize) - tableBytes, cluster);
                var length = (int)Math.Min(ChunkBytes, Math.Min(runBytes - done, stillNeeded));
                var data = buffer.Span[..length];
                if (lcn < 0)
                {
                    data.Clear(); // a hole: never written, so no records
                }
                else
                {
                    _volume.Read((lcn * cluster) + done, data);
                }

                if (carried > 0)
                {
                    var take = Math.Min(recordSize - carried, data.Length);
                    data[..take].CopyTo(carry.AsSpan(carried));
                    carried += take;
                    data = data[take..];
                    if (carried == recordSize)
                    {
                        parser.Add(carry, (uint)next++);
                        carried = 0;
                    }
                }

                while (data.Length >= recordSize && next < recordCount)
                {
                    parser.Add(data[..recordSize], (uint)next++);
                    data = data[recordSize..];
                }

                if (!data.IsEmpty && next < recordCount)
                {
                    data.CopyTo(carry);
                    carried = data.Length;
                }

                done += length;
                tableBytes += length;
            }
        }

        parser.Finish();
    }

    /// <summary>The runs of record 0's unnamed $DATA: where the whole table is. Null if record 0 isn't the table.</summary>
    private static List<(long Lcn, long Clusters)>? FindTableRuns(ReadOnlySpan<byte> record0)
    {
        var limit = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(record0[24..]), (uint)record0.Length);
        int at = BinaryPrimitives.ReadUInt16LittleEndian(record0[20..]);
        while (at + 16 <= limit)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record0[at..]);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(record0[(at + 4)..]);
            if (type == 0xFFFFFFFF || length < 16 || length > limit - at)
            {
                break;
            }

            var attribute = record0.Slice(at, (int)length);
            var isUnnamedData = type == 0x80 && attribute[9] == 0;
            if (isUnnamedData && attribute[8] != 0 && attribute.Length >= 64
                && BinaryPrimitives.ReadInt64LittleEndian(attribute[16..]) == 0)
            {
                int runsOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[32..]);
                return runsOffset < attribute.Length ? MftParser.DataRuns(attribute[runsOffset..]) : null;
            }

            at += (int)length;
        }

        return null;
    }

    private ulong ReadRootId()
    {
        var record = new byte[_geometry.BytesPerRecord];
        ReadRecord(RootRecord, record);
        if (!MftParser.TryFixUp(record) || (BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(22)) & 3) != 3)
        {
            throw new InvalidDataException("The drive's top folder couldn't be found in its file table.");
        }

        return ((ulong)BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(16)) << 48) | RootRecord;
    }

    /// <summary>Copies one record out of the table, a piece at a time if it crosses runs.</summary>
    private void ReadRecord(uint number, Span<byte> record)
    {
        var cluster = _geometry.BytesPerCluster;
        var wanted = (long)number * record.Length;
        var filled = 0;
        long runStart = 0;
        using var clusterBuffer = AlignedBuffer.Allocate(cluster);
        foreach (var (lcn, clusters) in _runs)
        {
            var runEnd = runStart + (clusters * cluster);
            while (filled < record.Length && wanted + filled < runEnd)
            {
                var offsetInRun = wanted + filled - runStart;
                var clusterIndex = offsetInRun / cluster;
                var inCluster = (int)(offsetInRun % cluster);
                if (lcn < 0)
                {
                    clusterBuffer.Span.Clear();
                }
                else
                {
                    _volume.Read((lcn + clusterIndex) * cluster, clusterBuffer.Span);
                }

                var take = Math.Min(cluster - inCluster, record.Length - filled);
                clusterBuffer.Span.Slice(inCluster, take).CopyTo(record[filled..]);
                filled += take;
            }

            if (filled == record.Length)
            {
                return;
            }

            runStart = runEnd;
        }

        throw new InvalidDataException("The drive's file table is shorter than it says.");
    }

    private static bool IsPowerOfTwo(int value, int minimum) => value >= minimum && (value & (value - 1)) == 0;

    private static long RoundUp(long value, int multiple) => (value + multiple - 1) / multiple * multiple;

    /// <summary>Native memory on a 4 KB boundary, which unbuffered reads need.</summary>
    private sealed unsafe class AlignedBuffer : IDisposable
    {
        private readonly int _length;
        private void* _memory;

        private AlignedBuffer(int length)
        {
            _length = length;
            _memory = NativeMemory.AlignedAlloc((nuint)length, Alignment);
        }

        public Span<byte> Span => new(_memory, _length);

        public static AlignedBuffer Allocate(long length) => new((int)length);

        public void Dispose()
        {
            NativeMemory.AlignedFree(_memory);
            _memory = null;
        }
    }
}
