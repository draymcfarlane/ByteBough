using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ByteBough.Core.Cleanup;

/// <summary>
/// One line of the clean-up log: when, which clean-up (<paramref name="Batch"/>), "recycle" or "move", from where,
/// to where, how big, and what happened (an <see cref="OutcomeKind"/> name).
/// </summary>
/// <param name="Title">The item's title in the review dialog ("npm cache"). Lines from before Phase 3 have none.</param>
/// <param name="Kind">The item's label kind (a <see cref="Labels.LabelKind"/> name), for History's titles.</param>
/// <param name="Folder">The folder a move went to; null for the Recycle Bin.</param>
public sealed record CleanupLogEntry(DateTime Utc, string Batch, string Action, string Path, string? To, long Size, string Result, string? Detail,
    string? Title = null, string? Kind = null, string? Folder = null)
{
    public static CleanupLogEntry For(ItemOutcome outcome, string batch, CleanupDestination destination, string? folder, DateTime utc) =>
        new(utc, batch, destination == CleanupDestination.RecycleBin ? "recycle" : "move",
            outcome.Path, outcome.NewPath, outcome.Size, outcome.Kind.ToString(), outcome.Detail,
            outcome.Item.Title,
            outcome.Item.Nodes.Count > 0 ? outcome.Item.Nodes[0].Label.Kind.ToString() : null,
            destination == CleanupDestination.Folder ? folder : null);
}

/// <summary>
/// The local clean-up log, %LOCALAPPDATA%\ByteBough\cleanup-log.jsonl (safety rule 5): one JSON object per line,
/// appended as each item finishes, so a crash halfway keeps every line before it. It never leaves the PC.
/// </summary>
public sealed class CleanupLog(string appDataFolder)
{
    public const string FileName = "cleanup-log.jsonl";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Lock _gate = new();

    public string FilePath { get; } = System.IO.Path.Combine(appDataFolder, FileName);

    public void Append(CleanupLogEntry entry)
    {
        var line = Utf8.GetBytes(JsonSerializer.Serialize(entry, JsonOptions) + "\n");
        lock (_gate)
        {
            Directory.CreateDirectory(appDataFolder);

            // One write per line, and other readers (the History page) may have the file open.
            using var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            stream.Write(line);
        }
    }

    /// <summary>
    /// Throws (IOException or UnauthorizedAccessException) when entries couldn't be appended. Executors call it
    /// before touching anything, so no clean-up runs without its log.
    /// </summary>
    public void CheckWritable()
    {
        lock (_gate)
        {
            Directory.CreateDirectory(appDataFolder);
            using var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        }
    }

    /// <summary>Every entry, oldest first. A damaged line (a crash mid-write, a hand edit) is skipped, not an error.</summary>
    public IReadOnlyList<CleanupLogEntry> ReadAll()
    {
        if (!File.Exists(FilePath))
        {
            return [];
        }

        var entries = new List<CleanupLogEntry>();
        using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Utf8);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                if (JsonSerializer.Deserialize<CleanupLogEntry>(line, JsonOptions) is { Batch: not null, Action: not null, Path: not null, Result: not null } entry)
                {
                    entries.Add(entry);
                }
            }
            catch (JsonException)
            {
                // skipped
            }
        }

        return entries;
    }
}
