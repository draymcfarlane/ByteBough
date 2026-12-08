using ByteBough.Core.Scanning;
using ByteBough.Windows.Scanning;
using static ByteBough.Windows.Tests.Scanning.FakeMftRecord;

namespace ByteBough.Windows.Tests.Scanning;

public class MftFileTableTests
{
    private const int RecordSize = 1024;
    private static readonly ulong Root = Id(5, 5);

    [Fact]
    public void The_file_table_is_read_across_its_fragments()
    {
        // 48 records (16 per fragment), the last fragment placed before the second on the drive.
        var volume = new FakeVolume(clusterSize: 4096, (10, 4), (40, 4), (20, 4));
        volume.Put(new FakeMftRecord(5, sequence: 5, folder: true).Standard().Name(Root, "."));
        volume.Put(new FakeMftRecord(16, sequence: 7, folder: true).Standard().Name(Root, "Folder"));
        volume.Put(new FakeMftRecord(31).Standard().Name(Root, "end of the second fragment.txt").ResidentData(4));
        volume.Put(new FakeMftRecord(32).Standard().Name(Id(16, 7), "a.txt").ResidentData(1));
        volume.Put(new FakeMftRecord(47).Standard().Name(Root, "last.bin").NonResidentData(8192, 8192));

        var table = MftFileTable.Open(volume, volume.Geometry(validRecords: 48));
        var records = ReadAll(table);

        Assert.Equal(Root, table.RootId);
        Assert.Equal(
            [("a.txt", Id(16, 7)), ("end of the second fragment.txt", Root), ("Folder", Root), ("last.bin", Root)],
            records.Select(r => (r.Name, r.ParentId)).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Records_past_the_valid_length_are_left_out()
    {
        var volume = new FakeVolume(clusterSize: 4096, (10, 6));
        volume.Put(new FakeMftRecord(5, sequence: 5, folder: true).Standard().Name(Root, "."));
        volume.Put(new FakeMftRecord(17).Standard().Name(Root, "kept.txt").ResidentData(1));
        volume.Put(new FakeMftRecord(19).Standard().Name(Root, "past the end.txt").ResidentData(1));

        var records = ReadAll(MftFileTable.Open(volume, volume.Geometry(validRecords: 19)));

        Assert.Equal(["kept.txt"], records.Select(r => r.Name));
    }

    [Fact]
    public void Clusters_smaller_than_a_record_can_split_it_between_fragments()
    {
        // 512-byte clusters: each fragment holds one and a half records.
        var volume = new FakeVolume(clusterSize: 512, (100, 3), (50, 3), (200, 3), (300, 3), (400, 3), (500, 3),
            (600, 3), (700, 3), (800, 3), (900, 3), (1000, 3), (1100, 3), (1200, 2));
        volume.Put(new FakeMftRecord(5, sequence: 5, folder: true).Standard().Name(Root, "."));
        volume.Put(new FakeMftRecord(16).Standard().Name(Root, "split.txt").ResidentData(2));
        volume.Put(new FakeMftRecord(17).Standard().Name(Root, "whole.txt").ResidentData(2));

        var records = ReadAll(MftFileTable.Open(volume, volume.Geometry(validRecords: 19)));

        Assert.Equal(["split.txt", "whole.txt"], records.Select(r => r.Name).Order());
    }

    [Fact]
    public void A_drive_without_a_file_table_is_refused()
    {
        var volume = new FakeVolume(clusterSize: 4096, (10, 4));
        volume.Put(new FakeMftRecord(5, sequence: 5, folder: true).Standard().Name(Root, "."));
        volume.Wipe(0);

        Assert.Throws<InvalidDataException>(() => MftFileTable.Open(volume, volume.Geometry(validRecords: 16)));
    }

    [Fact]
    public void A_file_table_whose_runs_dont_cover_it_is_refused()
    {
        // Record 0 lists 16 records' worth of clusters, but the table says 24 are in use: the rest of the runs
        // overflowed into other records (a very fragmented table), so a standard scan is safer.
        var volume = new FakeVolume(clusterSize: 4096, (10, 4));
        volume.Put(new FakeMftRecord(5, sequence: 5, folder: true).Standard().Name(Root, "."));

        Assert.Throws<InvalidDataException>(() => MftFileTable.Open(volume, volume.Geometry(validRecords: 24)));
    }

    [Theory]
    [InlineData(0, 1024)]
    [InlineData(3000, 1024)]
    [InlineData(4096, 100)]
    public void A_layout_that_isnt_NTFS_is_refused(int clusterSize, int recordSize)
    {
        var volume = new FakeVolume(clusterSize: 4096, (10, 4));

        Assert.Throws<InvalidDataException>(() => MftFileTable.Open(volume, new NtfsGeometry(clusterSize, recordSize, 10, 16 * 1024)));
    }

    [Fact]
    public void Cancelling_stops_the_read()
    {
        var volume = new FakeVolume(clusterSize: 4096, (10, 6));
        volume.Put(new FakeMftRecord(5, sequence: 5, folder: true).Standard().Name(Root, "."));
        var table = MftFileTable.Open(volume, volume.Geometry(validRecords: 24));

        Assert.Throws<OperationCanceledException>(() => table.ReadAll(_ => { }, new CancellationToken(canceled: true)));
    }

    private static List<IndexRecord> ReadAll(MftFileTable table)
    {
        var records = new List<IndexRecord>();
        table.ReadAll(records.Add, CancellationToken.None);
        return records;
    }

    /// <summary>
    /// A pretend drive: a byte array with the MFT laid out in the given fragments (first cluster, cluster count).
    /// Record 0 ($MFT) is written for you and describes those fragments, as on a real drive.
    /// </summary>
    private sealed class FakeVolume : IVolumeReader
    {
        private readonly int _clusterSize;
        private readonly (long Lcn, long Clusters)[] _fragments;
        private readonly byte[] _bytes;

        public FakeVolume(int clusterSize, params (long Lcn, long Clusters)[] fragments)
        {
            _clusterSize = clusterSize;
            _fragments = fragments;
            _bytes = new byte[(fragments.Max(f => f.Lcn + f.Clusters) + 1) * clusterSize];
            var mftBytes = fragments.Sum(f => f.Clusters) * clusterSize;
            Put(new FakeMftRecord(0).Standard().Name(Root, "$MFT").NonResidentData(mftBytes, mftBytes, runs: Runs()));
        }

        public NtfsGeometry Geometry(int validRecords) =>
            new(_clusterSize, RecordSize, _fragments[0].Lcn, (long)validRecords * RecordSize);

        public void Put(FakeMftRecord record) => Write(record.Number, record.Build(RecordSize));

        public void Wipe(uint number) => Write(number, new byte[RecordSize]);

        public void Read(long offset, Span<byte> buffer)
        {
            Assert.True(offset % 512 == 0 && buffer.Length % 512 == 0, $"unaligned read at {offset}, {buffer.Length} bytes");
            _bytes.AsSpan((int)offset, buffer.Length).CopyTo(buffer);
        }

        private void Write(uint number, byte[] record)
        {
            // Byte by byte through the fragments, so a record can straddle two of them.
            var mftOffset = (long)number * RecordSize;
            for (var i = 0; i < record.Length; i++)
            {
                _bytes[DiskOffset(mftOffset + i)] = record[i];
            }
        }

        private long DiskOffset(long mftOffset)
        {
            foreach (var (lcn, clusters) in _fragments)
            {
                var length = clusters * _clusterSize;
                if (mftOffset < length)
                {
                    return (lcn * _clusterSize) + mftOffset;
                }

                mftOffset -= length;
            }

            throw new ArgumentOutOfRangeException(nameof(mftOffset), "past the end of the fake file table");
        }

        private byte[] Runs()
        {
            var runs = new List<byte>();
            long previous = 0;
            foreach (var (lcn, clusters) in _fragments)
            {
                var length = BitConverter.GetBytes(clusters).AsSpan(0, 2).ToArray();
                var delta = BitConverter.GetBytes((int)(lcn - previous)).AsSpan(0, 3).ToArray();
                runs.Add(0x32);
                runs.AddRange(length);
                runs.AddRange(delta);
                previous = lcn;
            }

            runs.Add(0);
            return [.. runs];
        }
    }
}
