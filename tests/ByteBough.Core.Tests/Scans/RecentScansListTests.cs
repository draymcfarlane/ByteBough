using ByteBough.Core.Scans;

namespace ByteBough.Core.Tests.Scans;

public class RecentScansListTests
{
    private static readonly DateTime Start = new(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc);

    private static RecentScan Scan(string path, int day, string? resultFile = null) =>
        new(path, Start.AddDays(day), SizeOnDisk: 1000 + day, Files: 10 + day, resultFile);

    [Fact]
    public void Newest_scan_comes_first()
    {
        var list = RecentScansList.Load("");
        list.Add(Scan(@"C:\", 0));
        list.Add(Scan(@"E:\Games", 1));

        Assert.Equal([@"E:\Games", @"C:\"], list.Items.Select(s => s.Path));
    }

    [Fact]
    public void Same_path_twice_keeps_one_newer_entry()
    {
        var list = RecentScansList.Load("");
        var first = Scan(@"C:\Users\you\Downloads", 0, "old.bbscan");
        list.Add(first);
        list.Add(Scan(@"E:\Games", 1));

        var dropped = list.Add(Scan(@"c:\users\you\downloads\", 2, "new.bbscan"));

        Assert.Equal([first], dropped);
        Assert.Equal(2, list.Items.Count);
        Assert.Equal("new.bbscan", list.Items[0].ResultFile);
    }

    [Fact]
    public void Eleven_adds_keep_ten_and_drop_the_oldest()
    {
        var list = RecentScansList.Load("");
        for (var i = 0; i < 10; i++)
        {
            Assert.Empty(list.Add(Scan($@"C:\Folder{i}", i)));
        }

        var dropped = list.Add(Scan(@"C:\Folder10", 10));

        Assert.Equal(@"C:\Folder0", Assert.Single(dropped).Path);
        Assert.Equal(10, list.Items.Count);
        Assert.Equal(@"C:\Folder10", list.Items[0].Path);
    }

    [Fact]
    public void JSON_round_trips()
    {
        var list = RecentScansList.Load("");
        list.Add(Scan(@"C:\", 0));
        list.Add(Scan(@"E:\Games\PS4", 1, "e-games.bbscan"));

        var loaded = RecentScansList.Load(list.ToJson());

        Assert.Equal(list.Items, loaded.Items);
        Assert.Equal(DateTimeKind.Utc, loaded.Items[0].ScannedUtc.Kind);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[1, 2, 3]")]
    [InlineData("{\"version\": 1, \"scans\": [ { \"path\": null } ] }")]
    public void Corrupt_JSON_gives_an_empty_list(string json)
    {
        Assert.Empty(RecentScansList.Load(json).Items);
    }
}
