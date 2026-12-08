using System.Globalization;
using System.Text;
using ByteBough.Core.Paths;

namespace ByteBough.Core.Cleanup;

/// <summary>
/// History's "Export log (.csv)": every line of the clean-up log, one row each, for Excel or any text editor.
/// Quoting follows RFC 4180, and a cell that Excel would read as a formula (=, +, -, @) starts with a ' instead.
/// </summary>
public static class CleanupLogCsv
{
    public const string Header = "When,Clean-up,Action,What,Path,Went to,Size (bytes),Result,Detail";

    /// <summary>Writes the CSV text. Times are local; sizes are bytes; "Clean-up" is the row's title on the History page.</summary>
    public static void Write(IEnumerable<CleanupLogEntry> entries, TextWriter writer)
    {
        var list = entries as IReadOnlyList<CleanupLogEntry> ?? entries.ToList();
        var titles = CleanupHistory.From(list).Batches.ToDictionary(b => b.Id, b => b.Title, StringComparer.Ordinal);
        var invariant = CultureInfo.InvariantCulture;

        writer.Write(Header + "\r\n");
        foreach (var entry in list)
        {
            var went = CleanupHistory.Went(entry);
            var move = entry.Action == "move";
            WriteRow(writer,
            [
                CleanupHistory.AsUtc(entry.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", invariant),
                titles[entry.Batch],
                move ? "Move to folder" : "Move to Recycle Bin",
                entry.Title ?? WinPath.GetName(entry.Path),
                entry.Path,
                !went ? "" : move ? entry.To ?? "" : "Recycle Bin",
                entry.Size.ToString(invariant),
                CleanupHistory.ResultText(entry),
                entry.Detail ?? "",
            ]);
        }
    }

    /// <summary>Saves the CSV as UTF-8 with a byte order mark, so Excel reads accented names correctly. The stream stays open.</summary>
    public static void Save(IEnumerable<CleanupLogEntry> entries, Stream stream)
    {
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
        Write(entries, writer);
    }

    private static void WriteRow(TextWriter writer, string[] cells)
    {
        for (var i = 0; i < cells.Length; i++)
        {
            if (i > 0)
            {
                writer.Write(',');
            }

            writer.Write(Cell(cells[i]));
        }

        writer.Write("\r\n");
    }

    private static string Cell(string value)
    {
        // Excel runs a cell starting with one of these as a formula (CSV injection). Tab and carriage return too.
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }
}
