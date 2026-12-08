using System.Diagnostics;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Cleanup;

public class CleanupHistoryTests
{
    private const long MB = 1_048_576;
    private static readonly DateTime T0 = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

    private static CleanupLogEntry Entry(string batch, string path, long size, string? title = null, string? kind = null,
        string result = "Recycled", int seconds = 0, string action = "recycle", string? to = null, string? folder = null,
        string? detail = null) =>
        new(T0.AddSeconds(seconds), batch, action, path, to, size, result, detail, title, kind, folder);

    [Fact]
    public void Each_clean_up_is_one_row_newest_first()
    {
        var history = CleanupHistory.From(
        [
            Entry("a", @"C:\x\one", 10, "one", "Cache"),
            Entry("b", @"C:\x\two", 20, "two", "Cache", seconds: 86_400),
            Entry("a", @"C:\x\three", 30, "three", "Cache", seconds: 1),
        ]);

        Assert.Equal(["b", "a"], history.Batches.Select(b => b.Id));
        var a = history.Batches[1];
        Assert.Equal(T0, a.WhenUtc);
        Assert.Equal([@"C:\x\one", @"C:\x\three"], a.Items.Select(i => i.Path));
    }

    [Fact]
    public void A_single_item_row_is_titled_by_the_item()
    {
        var history = CleanupHistory.From(
        [
            Entry("a", @"C:\Steam\steamapps\shadercache\730", 2 * MB, "Steam shader cache", "Cache"),
            Entry("a", @"C:\Steam\steamapps\shadercache\440", 1 * MB, "Steam shader cache", "Cache", seconds: 1),
        ]);

        var row = Assert.Single(history.Batches);
        Assert.Equal("Steam shader cache", row.Title);
        Assert.Equal(3 * MB, row.Size);
    }

    [Fact]
    public void A_row_of_one_kind_counts_its_items()
    {
        var entries = Enumerable.Range(1, 214)
            .Select(i => Entry("a", $@"C:\Users\you\Downloads\file{i}.zip", MB, $"file{i}.zip", "OldDownload", seconds: i))
            .ToList();

        Assert.Equal("214 old downloads", Assert.Single(CleanupHistory.From(entries).Batches).Title);
    }

    [Fact]
    public void A_mixed_row_names_the_drive_and_kinds()
    {
        var twoKinds = CleanupHistory.From(
        [
            Entry("a", @"C:\Users\you\AppData\Local\npm-cache", 6_000 * MB, "npm cache", "Cache"),
            Entry("a", @"C:\Users\you\AppData\Local\Google\Chrome\User Data\Default\Cache", 900 * MB, "Chrome cache", "Cache"),
            Entry("a", @"C:\Users\you\AppData\Local\Microsoft\Edge\User Data\Default\Cache", 300 * MB, "Edge cache", "Cache"),
            Entry("a", @"C:\Users\you\Documents\report_v1.docx", 1 * MB, "report_v1 … v12.docx", "LikelyVersion"),
            Entry("a", @"C:\Users\you\Documents\report_v2.docx", 1 * MB, "report_v1 … v12.docx", "LikelyVersion"),
            Entry("a", @"C:\Users\you\Documents\Resume_final.pdf", 1 * MB, "Resume_final … final2.pdf", "LikelyVersion"),
        ]);

        // App files (AppOwned and AppData together) outweigh temp files; the smallest kind is left out.
        var fourKinds = CleanupHistory.From(
        [
            Entry("b", @"D:\Games\cache", 5 * MB, "cache", "Cache"),
            Entry("b", @"D:\Tools\XyzEditor", 2 * MB, "XyzEditor", "AppOwned"),
            Entry("b", @"D:\Data\Xyz", 2 * MB, "Xyz", "AppData"),
            Entry("b", @"D:\Temp\old", 3 * MB, "old", "Temp"),
            Entry("b", @"D:\Mystery", 1 * MB, "Mystery", "Unknown"),
        ]);

        Assert.Equal("5 items from C: (caches, old versions)", Assert.Single(twoKinds.Batches).Title);
        Assert.Equal("5 items from D: (caches, app files, temp files)", Assert.Single(fourKinds.Batches).Title);
    }

    [Fact]
    public void Your_files_and_unknown_items_only_name_a_mixed_row()
    {
        var history = CleanupHistory.From(
        [
            Entry("a", @"C:\Users\you\Videos\a.mov", 3 * MB, "a.mov", "YourFiles"),
            Entry("a", @"C:\Users\you\Videos\b.mov", 2 * MB, "b.mov", "YourFiles"),
            Entry("b", @"C:\Intel\Logs", 2 * MB, "Logs", "Unknown"),
            Entry("b", @"C:\Users\you\Videos\c.mov", 1 * MB, "c.mov", "YourFiles", seconds: 1),
        ]);

        Assert.Equal(["2 items from C: (other files, your files)", "2 items from C: (your files)"],
            history.Batches.Select(b => b.Title).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Rows_from_before_titles_were_logged_still_read()
    {
        var history = CleanupHistory.From(
        [
            Entry("a", @"C:\Users\you\Downloads\a.zip", MB),
            Entry("a", @"C:\Users\you\Downloads\b.zip", MB),
            Entry("a", @"C:\Users\you\Downloads\c.zip", MB),
            Entry("b", @"C:\Users\you\Downloads\setup.exe", MB, seconds: 10),
            Entry("c", @"C:\Users\you\Videos\big.mov", MB, action: "move", result: "Moved", to: @"E:\Archive\big.mov", seconds: 20),
        ]);

        Assert.Equal(["big.mov", "setup.exe", "3 items from C:"], history.Batches.Select(b => b.Title));
        Assert.Equal(@"E:\Archive", history.Batches[0].WentTo);
        Assert.Equal(@"E:\Archive", history.Batches[0].Folder);
    }

    [Fact]
    public void Only_what_went_counts_toward_the_size()
    {
        var history = CleanupHistory.From(
        [
            Entry("a", @"C:\a", 10, "a", "Cache"),
            Entry("a", @"C:\b", 20, "b", "Cache", result: "InUse", detail: "Open in Word"),
            Entry("a", @"C:\c", 40, "c", "Cache", result: "SkippedTooBig"),
        ]);

        var row = Assert.Single(history.Batches);
        Assert.Equal(10, row.Size);
        Assert.Equal(10, row.Freed);
        Assert.Equal("a", row.Title); // from what went
        Assert.Equal(
            [new HistoryItem(@"C:\a", 10, true, "In Recycle Bin"),
             new HistoryItem(@"C:\b", 20, false, "In use"),
             new HistoryItem(@"C:\c", 40, false, "Skipped: too big for Recycle Bin")],
            row.Items);
    }

    [Fact]
    public void Freed_counts_the_Recycle_Bin_and_moves_to_another_drive_only()
    {
        var history = CleanupHistory.From(
        [
            Entry("recycled", @"C:\a", 100, "a", "Cache"),
            Entry("other-drive", @"C:\b", 200, "b", "YourFiles", action: "move", result: "Moved", to: @"e:\Archive\b",
                folder: @"e:\Archive", seconds: 1),
            Entry("same-drive", @"C:\c", 400, "c", "YourFiles", action: "move", result: "Moved", to: @"C:\Archive\c",
                folder: @"C:\Archive", seconds: 2),
        ]);

        var byId = history.Batches.ToDictionary(b => b.Id);
        Assert.Equal(100, byId["recycled"].Freed);
        Assert.Equal(200, byId["other-drive"].Freed);
        Assert.Equal(0, byId["same-drive"].Freed);
        Assert.Equal(400, byId["same-drive"].Size);
        Assert.Equal(300, history.FreedTotal);
    }

    [Fact]
    public void A_move_row_shows_its_folder()
    {
        var history = CleanupHistory.From(
        [
            Entry("moved", @"C:\Users\you\Downloads\a.zip", MB, "a.zip", "OldDownload", action: "move", result: "Moved",
                to: @"E:\Archive\Downloads-2025\a.zip", folder: @"E:\Archive\Downloads-2025"),
            Entry("stuck", @"C:\Users\you\Downloads\b.zip", MB, "b.zip", "OldDownload", action: "move", result: "InUse",
                folder: @"E:\Archive", seconds: 1),
            Entry("recycled", @"C:\Users\you\Downloads\c.zip", MB, "c.zip", "OldDownload", seconds: 2),
        ]);

        var byId = history.Batches.ToDictionary(b => b.Id);
        Assert.Equal(@"E:\Archive\Downloads-2025", byId["moved"].WentTo);
        Assert.Equal(@"E:\Archive\Downloads-2025", byId["moved"].Folder);
        Assert.False(byId["moved"].ToRecycleBin);
        Assert.Equal(@"E:\Archive (nothing moved)", byId["stuck"].WentTo);
        Assert.Equal("Recycle Bin", byId["recycled"].WentTo);
        Assert.True(byId["recycled"].ToRecycleBin);
        Assert.Null(byId["recycled"].Folder);
    }

    [Fact]
    public void When_wording()
    {
        var now = new DateTime(2026, 12, 8, 14, 0, 0, DateTimeKind.Local);

        Assert.Equal("Today, 1:18 AM", HistoryWording.When(new DateTime(2026, 12, 8, 1, 18, 0, DateTimeKind.Local), now));
        Assert.Equal("Yesterday, 9:05 PM", HistoryWording.When(new DateTime(2026, 12, 7, 21, 5, 0, DateTimeKind.Local), now));
        Assert.Equal("Nov 28", HistoryWording.When(new DateTime(2026, 11, 28, 9, 0, 0, DateTimeKind.Local), now));
        Assert.Equal("Jan 1", HistoryWording.When(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Local), now));
        Assert.Equal("Nov 28, 2025", HistoryWording.When(new DateTime(2025, 11, 28, 9, 0, 0, DateTimeKind.Local), now));
    }

    [Fact]
    public void An_empty_log_has_no_rows()
    {
        using var temp = new TempFolder();

        var history = CleanupHistory.From(new CleanupLog(temp.Sub("ByteBough")).ReadAll());

        Assert.Empty(history.Batches);
        Assert.Equal(0, history.FreedTotal);
        Assert.Equal("No clean-ups yet. When you clean something up, it's listed here with where it went.", HistoryWording.Empty);
    }

    [Fact]
    public void A_damaged_line_does_not_hide_the_others()
    {
        using var temp = new TempFolder();
        var log = new CleanupLog(temp.Path);
        log.Append(Entry("a", @"C:\a", 10, "a", "Cache"));
        File.AppendAllText(log.FilePath, "{\"utc\":\"2026-12-07T10:00:01Z\",\"batch\":\"b\",\"pa\n");
        log.Append(Entry("c", @"C:\c", 30, "c", "Cache", seconds: 2));

        var history = CleanupHistory.From(log.ReadAll());

        Assert.Equal(["c", "a"], history.Batches.Select(b => b.Id));
    }

    [Fact]
    public void Ten_thousand_lines_load_in_under_a_second()
    {
        using var temp = new TempFolder();
        var log = new CleanupLog(temp.Path);
        var lines = Enumerable.Range(0, 10_000).Select(i =>
            $"{{\"utc\":\"2026-12-07T10:{i / 600 % 60:00}:{i / 10 % 60:00}Z\",\"batch\":\"batch-{i / 100}\",\"action\":\"recycle\","
            + $"\"path\":\"C:\\\\Users\\\\you\\\\Downloads\\\\file{i}.zip\",\"size\":{1000 + i},\"result\":\"Recycled\","
            + $"\"title\":\"file{i}.zip\",\"kind\":\"OldDownload\"}}");
        File.WriteAllLines(log.FilePath, lines);

        var clock = Stopwatch.StartNew();
        var history = CleanupHistory.From(log.ReadAll());
        clock.Stop();

        Assert.Equal(100, history.Batches.Count);
        Assert.All(history.Batches, b => Assert.Equal("100 old downloads", b.Title));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"took {clock.ElapsedMilliseconds} ms");
    }
}
