using System.Globalization;
using System.Text;
using ByteBough.Core.Cleanup;

namespace ByteBough.Core.Tests.Cleanup;

public class CleanupLogCsvTests
{
    private const string Header = "When,Clean-up,Action,What,Path,Went to,Size (bytes),Result,Detail";
    private static readonly DateTime T0 = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly CleanupLogEntry Recycled = new(T0, "a", "recycle", @"C:\Users\you\AppData\Local\npm-cache", null,
        10_485_760, "Recycled", null, "npm cache", "Cache", null);

    private static readonly CleanupLogEntry InUse = new(T0.AddSeconds(1), "a", "recycle", @"C:\Users\you\AppData\Local\Temp\x.tmp",
        null, 2048, "InUse", "Open in Word", "Temp files", "Temp", null);

    private static readonly CleanupLogEntry Moved = new(T0.AddDays(1), "b", "move", @"C:\Users\you\Videos\big.mov",
        @"E:\Archive\big.mov", 5000, "Moved", null, "big.mov", "YourFiles", @"E:\Archive");

    private static string Csv(params CleanupLogEntry[] entries)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        CleanupLogCsv.Write(entries, writer);
        return writer.ToString();
    }

    private static string Local(DateTime utc) => utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    [Fact]
    public void Csv_has_a_header_and_one_line_per_entry()
    {
        var lines = Csv(Recycled, InUse, Moved).Split("\r\n");

        Assert.Equal(
        [
            Header,
            $"{Local(Recycled.Utc)},npm cache,Move to Recycle Bin,npm cache,{Recycled.Path},Recycle Bin,10485760,In Recycle Bin,",
            $"{Local(InUse.Utc)},npm cache,Move to Recycle Bin,Temp files,{InUse.Path},,2048,In use,Open in Word",
            $"{Local(Moved.Utc)},big.mov,Move to folder,big.mov,{Moved.Path},E:\\Archive\\big.mov,5000,Moved,",
            "",
        ], lines);
    }

    [Fact]
    public void Csv_file_is_UTF8_with_a_BOM()
    {
        using var stream = new MemoryStream();

        CleanupLogCsv.Save([Recycled with { Title = "Résumé" }], stream);

        var bytes = stream.ToArray();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        Assert.Contains("Résumé", Encoding.UTF8.GetString(bytes[3..]));
    }

    [Fact]
    public void Commas_quotes_and_line_breaks_are_quoted()
    {
        var entry = Recycled with { Title = "report \"final\", v2", Path = @"C:\a,b\c.docx", Detail = "line one\nline two" };

        var line = Csv(entry).Split("\r\n")[1];

        Assert.Contains(",\"report \"\"final\"\", v2\",\"C:\\a,b\\c.docx\",", line);
        Assert.EndsWith(",\"line one\nline two\"", line);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")", "\"'=HYPERLINK(\"\"http://x\"\")\"")]
    [InlineData("+cmd", "'+cmd")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    public void Cells_that_look_like_formulas_are_made_safe(string title, string cell)
    {
        var line = Csv(Recycled with { Title = title, Detail = title }).Split("\r\n")[1];

        Assert.Contains($",{cell},", line);
        Assert.EndsWith($",{cell}", line);
    }

    [Fact]
    public void Csv_times_are_local_and_sizes_are_bytes()
    {
        var line = Csv(Recycled).Split("\r\n")[1];

        Assert.StartsWith(Local(T0) + ",", line);
        Assert.Contains(",10485760,", line);
    }
}
