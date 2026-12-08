using ByteBough.Core.Labels;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using ByteBough.Core.Suggestions;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Suggestions;

public class VersionGrouperTests
{
    private const long MB = 1_048_576;
    private static readonly DateTime Start = new(2025, 1, 1, 9, 0, 0, DateTimeKind.Utc);

    private readonly FakeDrive _drive = new();

    [Theory]
    [InlineData("report_v12.docx", "report.docx")]
    [InlineData("Report v2.docx", "report.docx")]
    [InlineData("report-v3.docx", "report.docx")]
    [InlineData("photo (1).jpg", "photo.jpg")]
    [InlineData("photo - Copy.jpg", "photo.jpg")]
    [InlineData("photo copy.jpg", "photo.jpg")]
    [InlineData("Resume_final2.pdf", "resume.pdf")]
    [InlineData("Resume_FINAL_real.pdf", "resume.pdf")]
    [InlineData("notes 2026-01-05.txt", "notes.txt")]
    [InlineData("notes_20260105.txt", "notes.txt")]
    [InlineData("notes 2026_01_05.txt", "notes.txt")]
    [InlineData("notes 05-01-2026.txt", "notes.txt")]
    [InlineData("report_v2 (1).docx", "report.docx")]
    [InlineData("invoice_1001.pdf", "invoice_1001.pdf")]
    [InlineData("photocopy.jpg", "photocopy.jpg")]
    [InlineData("README", "readme")]
    [InlineData("_tsc.js", "_tsc.js")]
    [InlineData("-1_-3.xwmc", "-1_-3.xwmc")]
    public void BaseName_drops_version_markers(string name, string expected)
    {
        Assert.Equal(expected, VersionGrouper.BaseName(name));
    }

    [Fact]
    public async Task Report_v1_to_v13_keeps_v13()
    {
        for (var v = 1; v <= 13; v++)
        {
            Add($@"Users\you\Documents\report_v{v}.docx", daysAfterStart: v);
        }

        var group = Assert.Single(await FindAsync());

        Assert.Equal(@"C:\Users\you\Documents", group.Folder);
        Assert.Equal("report_v13.docx", group.Newest.Name);
        Assert.Equal(12, group.Older.Count);
        Assert.Equal("report_v1.docx", group.Older[0].Name);
        Assert.Equal("report_v12.docx", group.Older[^1].Name);
    }

    [Fact]
    public async Task Resume_final_variants_group()
    {
        Add(@"Users\you\Documents\Resume_final.pdf", daysAfterStart: 1);
        Add(@"Users\you\Documents\Resume_final2.pdf", daysAfterStart: 3);
        Add(@"Users\you\Documents\Resume_FINAL_real.pdf", daysAfterStart: 2);

        var group = Assert.Single(await FindAsync());

        Assert.Equal("Resume_final2.pdf", group.Newest.Name);
        Assert.Equal(["Resume_final.pdf", "Resume_FINAL_real.pdf"], group.Older.Select(n => n.Name));
    }

    [Fact]
    public async Task Copy_markers_group()
    {
        Add(@"Users\you\Pictures\photo.jpg", daysAfterStart: 1);
        Add(@"Users\you\Pictures\photo (1).jpg", daysAfterStart: 2);
        Add(@"Users\you\Pictures\photo - Copy.jpg", daysAfterStart: 3);

        var group = Assert.Single(await FindAsync());

        Assert.Equal(3, group.Older.Count + 1);
    }

    [Fact]
    public async Task Dated_names_group()
    {
        Add(@"Users\you\Documents\notes 2026-01-05.txt", daysAfterStart: 1);
        Add(@"Users\you\Documents\notes_20260212.txt", daysAfterStart: 2);
        Add(@"Users\you\Documents\notes 2026_03_01.txt", daysAfterStart: 3);
        Add(@"Users\you\Documents\notes 05-04-2026.txt", daysAfterStart: 4);

        var group = Assert.Single(await FindAsync());

        Assert.Equal("notes 05-04-2026.txt", group.Newest.Name);
        Assert.Equal(3, group.Older.Count);
    }

    [Fact]
    public async Task Different_extensions_dont_group()
    {
        Add(@"Users\you\Documents\report_v1.docx", daysAfterStart: 1);
        Add(@"Users\you\Documents\report_v2.pdf", daysAfterStart: 2);

        Assert.Empty(await FindAsync());
    }

    [Fact]
    public async Task Different_folders_dont_group()
    {
        Add(@"Users\you\Documents\report_v1.docx", daysAfterStart: 1);
        Add(@"Users\you\Documents\Old\report_v2.docx", daysAfterStart: 2);

        Assert.Empty(await FindAsync());
    }

    [Fact]
    public async Task Plain_numbers_are_not_versions()
    {
        Add(@"Users\you\Documents\invoice_1001.pdf", daysAfterStart: 1);
        Add(@"Users\you\Documents\invoice_1002.pdf", daysAfterStart: 2);

        Assert.Empty(await FindAsync());
    }

    [Fact]
    public async Task A_leading_underscore_or_dash_is_part_of_the_name()
    {
        Add(@"Users\you\Documents\tsc.js", daysAfterStart: 2);
        Add(@"Users\you\Documents\_tsc.js", daysAfterStart: 1);
        Add(@"Users\you\Documents\1_-3.xwmc", daysAfterStart: 2);
        Add(@"Users\you\Documents\-1_-3.xwmc", daysAfterStart: 1);

        Assert.Empty(await FindAsync());
    }

    [Fact]
    public async Task Names_that_are_almost_all_marker_dont_group()
    {
        Add(@"Users\you\Documents\a_v1.txt", daysAfterStart: 1);
        Add(@"Users\you\Documents\a_v2.txt", daysAfterStart: 2);
        Add(@"Users\you\Documents\final.docx", daysAfterStart: 1);
        Add(@"Users\you\Documents\final2.docx", daysAfterStart: 2);

        Assert.Empty(await FindAsync());
    }

    [Fact]
    public async Task Online_only_files_are_left_out()
    {
        Add(@"Users\you\OneDrive\Documents\plan_v1.docx", daysAfterStart: 1, attributes: FileAttributes.Offline);
        Add(@"Users\you\OneDrive\Documents\plan_v2.docx", daysAfterStart: 2, attributes: (FileAttributes)0x400000);
        Add(@"Users\you\OneDrive\Documents\plan_v3.docx", daysAfterStart: 3);

        Assert.Empty(await FindAsync());
    }

    [Fact]
    public async Task Groups_that_free_the_most_space_come_first()
    {
        Add(@"Users\you\Documents\small_v1.txt", daysAfterStart: 1);
        Add(@"Users\you\Documents\small_v2.txt", daysAfterStart: 2);
        Add(@"Users\you\Videos\big_v1.mp4", daysAfterStart: 1, size: 50 * MB);
        Add(@"Users\you\Videos\big_v2.mp4", daysAfterStart: 2, size: 50 * MB);

        var groups = await FindAsync();

        Assert.Equal(["big_v2.mp4", "small_v2.txt"], groups.Select(g => g.Newest.Name));
    }

    [Fact]
    public async Task App_data_is_ignored()
    {
        Add(@"Users\you\AppData\Local\Tool\log_v1.txt", daysAfterStart: 1);
        Add(@"Users\you\AppData\Local\Tool\log_v2.txt", daysAfterStart: 2);

        Assert.Empty(await FindAsync());
    }

    private void Add(string path, int daysAfterStart, long size = MB, FileAttributes attributes = FileAttributes.Normal) =>
        _drive.File(path, size, lastWriteUtc: Start.AddDays(daysAfterStart), attributes: attributes);

    private async Task<IReadOnlyList<VersionGroup>> FindAsync() =>
        VersionGrouper.Find(await TestScan.RootOf(_drive, new AppDataLabeler()));

    /// <summary>AppData is labeled AppData; everything else is Your files.</summary>
    private sealed class AppDataLabeler : ILabeler
    {
        private static readonly Label AppData = new(LabelKind.AppData, "App data", "test", Selectable: false);

        public Label LabelFor(ScanNode node) =>
            WinPath.IsSameOrUnder(node.FullPath, TestFolders.You.LocalAppData) ? AppData : StubLabeler.Yours;
    }
}
