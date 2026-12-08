using System.Buffers.Binary;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Tests.Scanning;

public class DriveIndexStreamTests
{
    private const ulong Root = 5;
    private static readonly DateTime Written = new(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc);

    private static readonly IndexRecord[] Records =
    [
        new(10, Root, "Users", true, 0, 0, FileAttributes.Directory, 0, Written, Written),
        new(11, 10, "Café 日本語 😀.txt", false, 100, 4096, FileAttributes.Archive | FileAttributes.Hidden, 0, Written, Written),
        // File times of 0: the index has no time for it. They must come back as they went, not shift or fail.
        new(12, 10, "zero-times.bin", false, 7, 8, FileAttributes.Normal, 0, default, default),
        new(13, 10, "OneDrive", true, 0, 0, FileAttributes.Directory | FileAttributes.ReparsePoint, 0x9000601A, Written, Written),
    ];

    private static byte[] Write(DriveIndexStatus status, string? message, IEnumerable<IndexRecord> records)
    {
        using var stream = new MemoryStream();
        var writer = new DriveIndexWriter(stream);
        writer.WriteHeader(status, Root, message);
        foreach (var record in records)
        {
            writer.Write(record);
        }

        writer.Finish();
        return stream.ToArray();
    }

    private static DriveIndexReadResult Read(byte[] bytes) =>
        DriveIndexStream.Read(new MemoryStream(bytes), @"C:\", TestContext.Current.CancellationToken);

    [Fact]
    public void Records_round_trip()
    {
        var result = Read(Write(DriveIndexStatus.Ok, null, Records));

        Assert.Equal(DriveIndexStatus.Ok, result.Status);
        var index = Assert.IsType<DriveIndex>(result.Index);
        Assert.Equal(4, index.Count);
        Assert.Equal(new DirectoryEntry("Users", true, 0, 0, FileAttributes.Directory, 0, Written, Written, 10),
            Assert.Single(index.Read(@"C:\").Entries));
        Assert.Equal(
        [
            new DirectoryEntry("Café 日本語 😀.txt", false, 100, 4096, FileAttributes.Archive | FileAttributes.Hidden, 0, Written, Written, 11),
            new DirectoryEntry("OneDrive", true, 0, 0, FileAttributes.Directory | FileAttributes.ReparsePoint, 0x9000601A, Written, Written, 13),
            new DirectoryEntry("zero-times.bin", false, 7, 8, FileAttributes.Normal, 0, default, default, 12),
        ], index.Read(@"C:\Users").Entries);
    }

    [Fact]
    public void An_empty_drive_round_trips()
    {
        var result = Read(Write(DriveIndexStatus.Ok, null, []));

        Assert.Equal(DriveIndexStatus.Ok, result.Status);
        Assert.Empty(Assert.IsType<DriveIndex>(result.Index).Read(@"C:\").Entries);
    }

    [Theory]
    [InlineData(DriveIndexStatus.NotSupported, "This drive's file system has no index ByteBough can read.")]
    [InlineData(DriveIndexStatus.AccessDenied, "Reading the index needs admin.")]
    [InlineData(DriveIndexStatus.Failed, "The drive stopped answering.")]
    public void A_failure_status_carries_its_message(DriveIndexStatus status, string message)
    {
        var result = Read(Write(status, message, []));

        Assert.Equal(status, result.Status);
        Assert.Null(result.Index);
        Assert.Equal(message, result.Message);
    }

    [Fact]
    public void A_stream_cut_short_is_failed_not_a_crash()
    {
        var whole = Write(DriveIndexStatus.Ok, null, Records);
        Assert.Equal(4, Read(whole).Index?.Count); // whole, it reads; so each failure below is the cut's doing

        // Every cut, from an empty stream to one missing only the end marker: the helper died part-way.
        for (var length = 0; length < whole.Length; length++)
        {
            var result = Read(whole[..length]);

            Assert.True(result.Status == DriveIndexStatus.Failed, $"cut at {length} of {whole.Length} gave {result.Status}");
            Assert.Null(result.Index);
            Assert.False(string.IsNullOrWhiteSpace(result.Message));
        }
    }

    [Fact]
    public void Garbage_is_failed_not_a_crash()
    {
        var random = new Random(1234);
        for (var i = 0; i < 300; i++)
        {
            var bytes = new byte[random.Next(0, 400)];
            random.NextBytes(bytes);
            if (i % 2 == 0 && bytes.Length >= 4)
            {
                "BBIX"u8.CopyTo(bytes); // past the magic, so the rest of the header and the records get tried too
            }

            Assert.Equal(DriveIndexStatus.Failed, Read(bytes).Status);
        }
    }

    [Fact]
    public void A_newer_format_is_failed()
    {
        var bytes = Write(DriveIndexStatus.Ok, null, Records);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), 2); // the version follows the 4-byte magic

        var result = Read(bytes);

        Assert.Equal(DriveIndexStatus.Failed, result.Status);
        Assert.Contains("newer", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(1_000_000)]
    public void A_huge_name_is_failed_without_allocating_it(int claimedRecordBytes)
    {
        // A header, then a record claiming to be huge, as a broken or hostile helper might send.
        var header = Write(DriveIndexStatus.Ok, null, []);
        var bytes = new byte[header.Length - 4 + 4 + 64];
        header.AsSpan(0, header.Length - 4).CopyTo(bytes);   // drop the end marker
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(header.Length - 4), claimedRecordBytes);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = Read(bytes);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(DriveIndexStatus.Failed, result.Status);
        Assert.True(allocated < 512 * 1024, $"allocated {allocated:N0} bytes");
    }

    [Fact]
    public void Too_many_records_is_failed()
    {
        var bytes = Write(DriveIndexStatus.Ok, null, Records);

        var result = DriveIndexStream.Read(new MemoryStream(bytes), @"C:\", TestContext.Current.CancellationToken, maxRecords: 3);

        Assert.Equal(DriveIndexStatus.Failed, result.Status);
        Assert.Null(result.Index);
        Assert.Equal(100_000_000, DriveIndexStream.MaxRecords);
    }

    [Fact]
    public void Cancelling_stops_reading()
    {
        var many = Enumerable.Range(0, 20_000)
            .Select(i => new IndexRecord((ulong)(100 + i), Root, $"file{i}.bin", false, i, i, FileAttributes.Normal, 0, Written, Written));
        var bytes = Write(DriveIndexStatus.Ok, null, many);
        using var cancel = new CancellationTokenSource();
        var stream = new CancelPartWay(bytes, cancel, afterBytes: bytes.Length / 4);

        Assert.Throws<OperationCanceledException>(() => DriveIndexStream.Read(stream, @"C:\", cancel.Token));
        Assert.True(stream.Position < bytes.Length, "it read to the end instead of stopping");
    }

    /// <summary>A stream that cancels once this many bytes have been read, like the user pressing Cancel mid-read.</summary>
    private sealed class CancelPartWay(byte[] bytes, CancellationTokenSource cancel, int afterBytes) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count) => Cancelling(base.Read(buffer, offset, Math.Min(count, 4096)));

        public override int Read(Span<byte> buffer) => Cancelling(base.Read(buffer[..Math.Min(buffer.Length, 4096)]));

        private int Cancelling(int read)
        {
            if (Position >= afterBytes)
            {
                cancel.Cancel();
            }

            return read;
        }
    }
}
