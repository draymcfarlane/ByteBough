using System.Text.Json;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Cleanup;

public class CleanupLogTests
{
    private static readonly DateTime Ten = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

    private static readonly CleanupLogEntry First =
        new(Ten, "batch-1", "recycle", @"C:\Users\you\Downloads\a.zip", null, 10_485_760, "Recycled", null);

    private static readonly CleanupLogEntry Second = First with
    {
        Utc = Ten.AddSeconds(2), Path = @"C:\Users\you\Documents\Résumé.docx", Result = "InUse", Detail = "Open in Word",
    };

    [Fact]
    public void Log_writes_one_json_line_per_entry()
    {
        using var temp = new TempFolder();
        var log = new CleanupLog(temp.Path);

        log.Append(First);
        log.Append(Second);

        var lines = File.ReadAllLines(System.IO.Path.Combine(temp.Path, "cleanup-log.jsonl"));
        Assert.Equal(2, lines.Length);
        Assert.All(lines, line => Assert.Equal(JsonValueKind.Object, JsonDocument.Parse(line).RootElement.ValueKind));
        Assert.Equal([First, Second], new CleanupLog(temp.Path).ReadAll());
    }

    [Fact]
    public void Log_skips_a_corrupt_line_when_reading()
    {
        using var temp = new TempFolder();
        var log = new CleanupLog(temp.Path);
        log.Append(First);
        File.AppendAllText(System.IO.Path.Combine(temp.Path, "cleanup-log.jsonl"), "{\"utc\":\"2026-12-07T10:00:01Z\",\"pa\n\n[1,2]\nnull\n");
        log.Append(Second);

        Assert.Equal([First, Second], log.ReadAll());
    }

    [Fact]
    public void Log_makes_its_folder_and_reads_as_empty_before_the_first_entry()
    {
        using var temp = new TempFolder();
        var log = new CleanupLog(temp.Sub("ByteBough"));

        Assert.Empty(log.ReadAll());
        log.Append(First);

        Assert.Equal([First], log.ReadAll());
    }

    [Fact]
    public void Log_check_fails_when_the_log_cant_be_written()
    {
        using var temp = new TempFolder();
        var notAFolder = temp.Sub("a-file");
        File.WriteAllText(notAFolder, "");

        Assert.ThrowsAny<IOException>(() => new CleanupLog(notAFolder).CheckWritable());

        var fine = new CleanupLog(temp.Sub("ByteBough"));
        fine.CheckWritable();
        Assert.Empty(fine.ReadAll());
    }

    [Fact]
    public void Log_entry_for_an_outcome()
    {
        var item = new CleanupItem("a.zip", [], 100);

        var recycled = CleanupLogEntry.For(new ItemOutcome(item, @"C:\a.zip", OutcomeKind.Recycled, 100), "b", CleanupDestination.RecycleBin, Ten);
        var moved = CleanupLogEntry.For(
            new ItemOutcome(item, @"C:\a.zip", OutcomeKind.Moved, 100, @"E:\Archive\a (2).zip"), "b", CleanupDestination.Folder, Ten);
        var inUse = CleanupLogEntry.For(
            new ItemOutcome(item, @"C:\a.zip", OutcomeKind.InUse, 100, Detail: "Open in 7-Zip"), "b", CleanupDestination.RecycleBin, Ten);

        Assert.Equal(new CleanupLogEntry(Ten, "b", "recycle", @"C:\a.zip", null, 100, "Recycled", null), recycled);
        Assert.Equal(new CleanupLogEntry(Ten, "b", "move", @"C:\a.zip", @"E:\Archive\a (2).zip", 100, "Moved", null), moved);
        Assert.Equal(new CleanupLogEntry(Ten, "b", "recycle", @"C:\a.zip", null, 100, "InUse", "Open in 7-Zip"), inUse);
    }
}
