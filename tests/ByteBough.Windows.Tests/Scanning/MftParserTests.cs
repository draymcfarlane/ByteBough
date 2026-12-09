using ByteBough.Core.Scanning;
using ByteBough.Windows.Scanning;
using static ByteBough.Windows.Tests.Scanning.FakeMftRecord;

namespace ByteBough.Windows.Tests.Scanning;

public class MftParserTests
{
    private static readonly ulong Root = Id(5, 5);
    private static readonly DateTime Written = new(2023, 3, 4, 5, 6, 7, DateTimeKind.Utc);
    private static readonly DateTime Accessed = new(2024, 8, 9, 10, 11, 12, DateTimeKind.Utc);

    [Fact]
    public void A_file_gets_its_name_parent_sizes_times_and_attributes()
    {
        var file = new FakeMftRecord(100, sequence: 3)
            .Standard(FileAttributes.Archive | FileAttributes.ReadOnly, Written, Accessed)
            .Name(Root, "notes.txt", space: 3)
            .ResidentData(10);

        var record = Assert.Single(Parse(file));

        Assert.Equal(new IndexRecord(Id(100, 3), Root, "notes.txt", IsFolder: false, LogicalSize: 10, AllocatedSize: 16,
            FileAttributes.Archive | FileAttributes.ReadOnly, ReparseTag: 0, Written, Accessed), record);
    }

    [Fact]
    public void A_large_file_takes_its_sizes_from_the_unnamed_data_stream()
    {
        var file = new FakeMftRecord(101).Standard().Name(Root, "video.mp4")
            .ResidentData(26, stream: "Zone.Identifier")
            .NonResidentData(size: 5_000_000, allocated: 5_001_216)
            .NonResidentData(size: 9_999, allocated: 12_288, stream: "extra");

        var record = Assert.Single(Parse(file));

        Assert.Equal((5_000_000L, 5_001_216L), (record.LogicalSize, record.AllocatedSize));
    }

    [Theory]
    [InlineData(0x0001)] // compressed
    [InlineData(0x8000)] // sparse
    public void A_compressed_or_sparse_file_takes_the_room_it_really_uses(ushort flags)
    {
        var file = new FakeMftRecord(102).Standard().Name(Root, "packed.log")
            .NonResidentData(size: 1_000_000, allocated: 1_015_808, totalAllocated: 200_704, flags: flags);

        var record = Assert.Single(Parse(file));

        Assert.Equal((1_000_000L, 200_704L), (record.LogicalSize, record.AllocatedSize));
    }

    [Fact]
    public void A_file_compacted_by_Windows_takes_the_room_of_its_compressed_stream()
    {
        // "compact /exe" (and CompactOS) keep the data in a WofCompressedData stream; the main stream is empty sparse space.
        var file = new FakeMftRecord(103).Standard(FileAttributes.Archive | FileAttributes.SparseFile | FileAttributes.ReparsePoint)
            .Name(Root, "app.exe")
            .Reparse(0x80000017)
            .NonResidentData(size: 3_000_000, allocated: 3_002_368, totalAllocated: 0, flags: 0x8000)
            .NonResidentData(size: 900_000, allocated: 901_120, stream: "WofCompressedData");

        var record = Assert.Single(Parse(file));

        Assert.Equal((3_000_000L, 901_120L), (record.LogicalSize, record.AllocatedSize));
        // Windows shows it as an ordinary file (the overlay filter hides the reparse point), and so does the index.
        Assert.Equal((FileAttributes.Archive, 0u), (record.Attributes, record.ReparseTag));
    }

    [Fact]
    public void A_folder_has_no_size_and_carries_the_folder_attribute()
    {
        var folder = new FakeMftRecord(104, folder: true).Standard(FileAttributes.Hidden).Name(Root, "AppData");

        var record = Assert.Single(Parse(folder));

        Assert.True(record.IsFolder);
        Assert.Equal((0L, 0L), (record.LogicalSize, record.AllocatedSize));
        Assert.Equal(FileAttributes.Hidden | FileAttributes.Directory, record.Attributes);
    }

    [Fact]
    public void A_file_with_no_attributes_is_normal()
    {
        var file = new FakeMftRecord(105).Standard(attributes: 0).Name(Root, "plain.txt").ResidentData(1);

        Assert.Equal(FileAttributes.Normal, Assert.Single(Parse(file)).Attributes);
    }

    [Fact]
    public void Short_DOS_names_are_left_out_and_every_long_name_is_kept()
    {
        var file = new FakeMftRecord(106, sequence: 2).Standard()
            .Name(Root, "LONGFI~1.TXT", space: 2)
            .Name(Root, "Long file name.txt", space: 1)
            .Name(Id(300, 1), "hard link.txt", space: 0)
            .Name(Id(301, 1), "SHORT.TXT", space: 3)
            .ResidentData(5);

        var records = Parse(file);

        Assert.Equal(
            [("Long file name.txt", Root), ("hard link.txt", Id(300, 1)), ("SHORT.TXT", Id(301, 1))],
            records.Select(r => (r.Name, r.ParentId)));
        Assert.All(records, r => Assert.Equal(Id(106, 2), r.FileId));
    }

    [Fact]
    public void NTFS_own_files_are_left_out_but_whats_in_the_top_folder_is_kept()
    {
        var records = Parse(
            new FakeMftRecord(0).Standard().Name(Root, "$MFT").NonResidentData(1 << 20, 1 << 20),
            new FakeMftRecord(3).Standard().Name(Root, "$Volume").ResidentData(0),
            new FakeMftRecord(5, sequence: 5, folder: true).Standard().Name(Root, "."),
            new FakeMftRecord(11, sequence: 11, folder: true).Standard().Name(Root, "$Extend"),
            new FakeMftRecord(40).Standard().Name(Id(11, 11), "$UsnJrnl").ResidentData(0),
            new FakeMftRecord(41).Standard().Name(Root, "pagefile.sys").NonResidentData(4096, 4096));

        Assert.Equal(["pagefile.sys"], records.Select(r => r.Name));
    }

    [Fact]
    public void Unused_and_damaged_records_are_skipped()
    {
        var unused = new FakeMftRecord(110, inUse: false).Standard().Name(Root, "deleted.txt").ResidentData(3).Build();
        var torn = new FakeMftRecord(111).Standard().Name(Root, "torn.txt").ResidentData(3).Build();
        torn[1022] ^= 0xFF; // the end of the second stretch no longer holds the check number: a half-written record
        var bad = new FakeMftRecord(112).Standard().Name(Root, "bad.txt").ResidentData(3).Build();
        "BAAD"u8.CopyTo(bad);
        var empty = new byte[1024];
        var good = new FakeMftRecord(115).Standard().Name(Root, "good.txt").ResidentData(3).Build();

        var records = new List<IndexRecord>();
        var parser = new MftParser(records.Add);
        parser.Add(unused, 110);
        parser.Add(torn, 111);
        parser.Add(bad, 112);
        parser.Add(empty, 114);
        parser.Add(good, 115);
        parser.Finish();

        Assert.Equal(["good.txt"], records.Select(r => r.Name));
    }

    [Theory]
    [InlineData(0)]         // length 0 would never move on
    [InlineData(4000)]      // runs past the end of the record
    public void A_record_with_a_broken_attribute_is_skipped_safely(uint length)
    {
        var broken = new byte[16];
        BitConverter.GetBytes(0x80u).CopyTo(broken, 0);
        BitConverter.GetBytes(length).CopyTo(broken, 4);
        var file = new FakeMftRecord(114).Standard().Name(Root, "broken.bin").Raw(broken);

        Assert.Empty(Parse(file));
    }

    [Fact]
    public void A_reparse_point_gets_its_tag_from_the_record()
    {
        var junction = new FakeMftRecord(120, folder: true).Standard(FileAttributes.ReparsePoint).Name(Root, "link").Reparse(0xA0000003);

        Assert.Equal(0xA0000003u, Assert.Single(Parse(junction)).ReparseTag);
    }

    [Fact]
    public void A_reparse_point_whose_data_is_stored_elsewhere_has_an_unknown_tag()
    {
        // Its data (and tag) isn't fetched, so it could be a junction or a OneDrive folder: the walker treats a folder
        // with tag 0 as one it couldn't read, never as an empty junction that could be ticked.
        var link = new FakeMftRecord(121, folder: true).Standard(FileAttributes.ReparsePoint).Name(Root, "odd link")
            .Reparse(0x9000001A, resident: false);

        Assert.Equal(0u, Assert.Single(Parse(link)).ReparseTag);
    }

    [Fact]
    public void The_extended_attributes_flag_is_not_mistaken_for_recall_on_open()
    {
        // NTFS marks "has extended attributes" with 0x40000, the value Windows also uses for a cloud file's "recall on open".
        const FileAttributes SameBit = (FileAttributes)0x40000;
        var records = Parse(
            new FakeMftRecord(130).Standard(FileAttributes.Archive | SameBit).Name(Root, "program.dll").ExtendedAttributes().ResidentData(9),
            new FakeMftRecord(131).Standard(FileAttributes.Archive | FileAttributes.ReparsePoint | SameBit).Name(Root, "cloud.docx")
                .Reparse(0x9000001A).NonResidentData(50_000, 0, totalAllocated: 0, flags: 0x8000));

        Assert.Equal(FileAttributes.Archive, records[0].Attributes);
        Assert.Equal(FileAttributes.Archive | FileAttributes.ReparsePoint | SameBit, records[1].Attributes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Attributes_spread_over_extension_records_are_joined(bool extensionFirst)
    {
        var baseRecord = new FakeMftRecord(200, sequence: 2).Standard(FileAttributes.Archive, Written, Accessed)
            .AttributeList().Name(Root, "many links.bin");
        var extension = new FakeMftRecord(300, baseRecord: Id(200, 2))
            .Name(Id(250, 1), "another link.bin").NonResidentData(size: 70_000, allocated: 73_728);
        var stale = new FakeMftRecord(301, baseRecord: Id(200, 1)).Name(Root, "from a deleted file.bin");

        var records = extensionFirst ? Parse(extension, stale, baseRecord) : Parse(baseRecord, stale, extension);

        Assert.Equal(
            [("another link.bin", Id(250, 1)), ("many links.bin", Root)],
            records.Select(r => (r.Name, r.ParentId)).Order());
        Assert.All(records, r =>
        {
            Assert.Equal(Id(200, 2), r.FileId);
            Assert.Equal((70_000L, 73_728L), (r.LogicalSize, r.AllocatedSize));
            Assert.Equal(Written, r.LastWriteUtc);
        });
    }

    [Fact]
    public void Extension_records_whose_file_never_appears_are_dropped()
    {
        var orphan = new FakeMftRecord(310, baseRecord: Id(205, 1)).Name(Root, "orphan.bin").ResidentData(1);

        Assert.Empty(Parse(orphan));
    }

    [Fact]
    public void Data_runs_are_decoded()
    {
        byte[] runs =
        [
            0x31, 0x20, 0x00, 0x00, 0x0A,  // 32 clusters at 0x0A0000
            0x11, 0x10, 0xF0,              // 16 clusters, 16 back
            0x01, 0x08,                    // 8 clusters of nothing (sparse)
            0x00,
        ];

        Assert.Equal([(655_360L, 32L), (655_344L, 16L), (-1L, 8L)], MftParser.DataRuns(runs));
    }

    private static List<IndexRecord> Parse(params FakeMftRecord[] files)
    {
        var records = new List<IndexRecord>();
        var parser = new MftParser(records.Add);
        foreach (var file in files)
        {
            parser.Add(file.Build(), file.Number);
        }

        parser.Finish();
        return records;
    }
}
