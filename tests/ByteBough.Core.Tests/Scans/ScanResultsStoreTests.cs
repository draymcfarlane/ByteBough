using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Core.Settings;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Scans;

public sealed class ScanResultsStoreTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

    private readonly TempFolder _temp = new();

    private string AppData => _temp.Sub("appdata");

    private string Chosen => _temp.Sub("chosen");

    public void Dispose() => _temp.Dispose();

    private static ScanResultHeader Header(string path, int minute, ScanOutcome outcome = ScanOutcome.Completed) =>
        new(ScanResultFile.CurrentVersion, path, Start.AddMinutes(minute), ExpectedBytes: null, outcome);

    private static Task<ScanNode> SmallTree() =>
        TestScan.RootOf(new FakeDrive().File(@"Users\you\a.txt", 4096).File(@"Users\you\b.txt", 8192));

    private AppSettings Full => new(SaveFullResults: true, ResultsFolder: Chosen);

    [Fact]
    public async Task Full_results_write_a_bbscan_in_the_chosen_folder()
    {
        var root = await SmallTree();
        var store = new ScanResultsStore(AppData);

        var scan = store.Record(Header(@"C:\", 0), root, Full);

        Assert.NotNull(scan.ResultFile);
        Assert.True(File.Exists(scan.ResultFile));
        Assert.Equal(Path.GetFullPath(Chosen), Path.GetDirectoryName(scan.ResultFile));
        Assert.EndsWith(".bbscan", scan.ResultFile);
        Assert.Equal(root.SizeOnDisk, scan.SizeOnDisk);
        Assert.Equal(root.FileCount, scan.Files);

        // The index stays in ByteBough's own folder, and a new store (the next app start) reads it back.
        Assert.True(File.Exists(Path.Combine(AppData, "recent-scans.json")));
        Assert.False(File.Exists(Path.Combine(Chosen, "recent-scans.json")));
        var reopened = new ScanResultsStore(AppData);
        var saved = Assert.Single(reopened.Recent);
        Assert.Equal(scan, saved);

        var opened = reopened.Open(saved);
        Assert.NotNull(opened);
        Assert.Equal(@"C:\", opened.Value.Header.RootPath);
        ScanResultFileTests.AssertSameTree(root, opened.Value.Root);
    }

    [Fact]
    public async Task Default_folder_is_scans_under_app_data()
    {
        var store = new ScanResultsStore(AppData);

        var scan = store.Record(Header(@"C:\", 0), await SmallTree(), new AppSettings());

        Assert.Equal(Path.GetFullPath(Path.Combine(AppData, "scans")), Path.GetDirectoryName(scan.ResultFile));
    }

    [Fact]
    public async Task Summary_only_writes_no_result_file()
    {
        var store = new ScanResultsStore(AppData);

        var scan = store.Record(Header(@"C:\", 0), await SmallTree(), Full with { SaveFullResults = false });

        Assert.Null(scan.ResultFile);
        Assert.Equal(scan, Assert.Single(store.Recent));
        Assert.Null(store.Open(scan));
        Assert.Empty(Directory.GetFiles(_temp.Path, "*.bbscan", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Eleventh_scan_removes_the_oldest_result_file()
    {
        var root = await SmallTree();
        var store = new ScanResultsStore(AppData);
        var scans = Enumerable.Range(0, 11).Select(i => store.Record(Header($@"E:\Folder{i}", i), root, Full)).ToList();

        Assert.False(File.Exists(scans[0].ResultFile));
        Assert.All(scans.Skip(1), s => Assert.True(File.Exists(s.ResultFile)));
        Assert.Equal(10, Directory.GetFiles(Chosen, "*.bbscan").Length);
        Assert.Equal(scans.Skip(1).Reverse().Select(s => s.Path), store.Recent.Select(s => s.Path));
    }

    [Fact]
    public async Task Scanning_the_same_path_again_replaces_its_result_file()
    {
        var root = await SmallTree();
        var store = new ScanResultsStore(AppData);

        var first = store.Record(Header(@"C:\", 0), root, Full);
        var second = store.Record(Header(@"C:\", 5), root, Full);

        Assert.False(File.Exists(first.ResultFile));
        Assert.True(File.Exists(second.ResultFile));
        Assert.Equal(second, Assert.Single(store.Recent));
    }

    [Fact]
    public async Task Same_path_in_the_same_second_keeps_the_new_file()
    {
        var root = await SmallTree();
        var store = new ScanResultsStore(AppData);

        store.Record(Header(@"C:\", 0), root, Full);
        var again = store.Record(Header(@"C:\", 0), root, Full);

        Assert.True(File.Exists(again.ResultFile));
        Assert.NotNull(store.Open(again));
    }

    [Fact]
    public async Task Never_removes_a_file_without_our_header()
    {
        var root = await SmallTree();
        var store = new ScanResultsStore(AppData);
        var first = store.Record(Header(@"E:\Folder0", 0), root, Full);
        File.WriteAllText(first.ResultFile!, "someone else's file that happens to have this name");

        for (var i = 1; i <= 10; i++)
        {
            store.Record(Header($@"E:\Folder{i}", i), root, Full);
        }

        Assert.DoesNotContain(store.Recent, s => s.Path == @"E:\Folder0");
        Assert.Equal("someone else's file that happens to have this name", File.ReadAllText(first.ResultFile!));
    }

    [Fact]
    public async Task Never_removes_a_file_that_isnt_a_bbscan()
    {
        // An index entry pointing at "notes.txt" (a damaged or edited index). Even with our header inside, it stays.
        var root = await SmallTree();
        var notes = _temp.Sub("notes.txt");
        using (var stream = File.Create(notes))
        {
            ScanResultFile.Write(stream, Header(@"C:\", 0), root);
        }

        var list = RecentScansList.Load("");
        list.Add(new RecentScan(@"C:\", Start, 1, 1, notes));
        Directory.CreateDirectory(AppData);
        File.WriteAllText(Path.Combine(AppData, "recent-scans.json"), list.ToJson());

        new ScanResultsStore(AppData).Record(Header(@"C:\", 5), root, Full);

        Assert.True(File.Exists(notes));
    }

    [Fact]
    public async Task Open_returns_null_when_the_file_is_gone()
    {
        var store = new ScanResultsStore(AppData);
        var scan = store.Record(Header(@"C:\", 0), await SmallTree(), Full);
        File.Delete(scan.ResultFile!);

        Assert.Null(store.Open(scan));
    }

    [Fact]
    public async Task Open_returns_null_when_the_file_is_damaged()
    {
        var store = new ScanResultsStore(AppData);
        var scan = store.Record(Header(@"C:\", 0), await SmallTree(), Full);
        var bytes = File.ReadAllBytes(scan.ResultFile!);
        File.WriteAllBytes(scan.ResultFile!, bytes[..(bytes.Length / 2)]);

        Assert.Null(store.Open(scan));
    }

    [Fact]
    public async Task Cancelled_scan_reopens_as_cancelled()
    {
        var store = new ScanResultsStore(AppData);
        var scan = store.Record(Header(@"C:\", 0, ScanOutcome.Cancelled), await SmallTree(), Full);

        Assert.Equal(ScanOutcome.Cancelled, store.Open(scan)?.Header.Outcome);
    }

    [Fact]
    public async Task No_tmp_file_is_left_after_saving()
    {
        var store = new ScanResultsStore(AppData);

        store.Record(Header(@"C:\", 0), await SmallTree(), Full);

        Assert.Empty(Directory.GetFiles(_temp.Path, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task SavedBytes_adds_up_the_result_files()
    {
        var root = await SmallTree();
        var store = new ScanResultsStore(AppData);
        var a = store.Record(Header(@"C:\", 0), root, Full);
        var b = store.Record(Header(@"D:\", 1), root, Full);

        Assert.Equal(new FileInfo(a.ResultFile!).Length + new FileInfo(b.ResultFile!).Length, store.SavedBytes());
    }

    // A clean-up saves the updated tree again. Home should still say when the scan was made.
    [Fact]
    public async Task Resaving_keeps_the_scan_date()
    {
        var store = new ScanResultsStore(AppData);
        var first = store.Record(Header(@"D:\", 0), await SmallTree(), Full);
        store.Record(Header(@"C:\", 5), await SmallTree(), Full);
        var saved = store.Open(first)!.Value;
        var session = ScanSession.FromSaved(new ScanRequest(@"D:\", ExpectedBytes: null, MaxParallelism: 1),
            saved.Root, saved.Header.Outcome, saved.Header.ScannedUtc);

        var resaved = store.Record(ScanResultHeader.For(session), session.Root, Full);

        Assert.Equal(Start, resaved.ScannedUtc);
        Assert.Equal(Start, store.Open(resaved)?.Header.ScannedUtc);
        Assert.Equal(first.ResultFile, resaved.ResultFile);
        Assert.Equal([@"C:\", @"D:\"], store.Recent.Select(s => s.Path)); // still in date order
        Assert.Equal([@"C:\", @"D:\"], new ScanResultsStore(AppData).Recent.Select(s => s.Path));
    }

    [Fact]
    public async Task Recent_scans_say_when_a_scan_did_not_finish()
    {
        var store = new ScanResultsStore(AppData);
        store.Record(Header(@"C:\", 0, ScanOutcome.Cancelled), await SmallTree(), Full);
        store.Record(Header(@"D:\", 1), await SmallTree(), new AppSettings(SaveFullResults: false));

        Assert.Equal([(@"D:\", false), (@"C:\", true)], store.Recent.Select(s => (s.Path, s.Partial)));

        // The next app start reads it back.
        var reopened = new ScanResultsStore(AppData).Recent;
        Assert.Equal([(@"D:\", false), (@"C:\", true)], reopened.Select(s => (s.Path, s.Partial)));
    }
}
