using System.Text.Json;
using System.Text.Json.Serialization;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Paths;

namespace ByteBough.Core.Settings;

/// <summary>Reads and writes settings.json. A missing or damaged file gives the defaults, never an error.</summary>
public static class SettingsFile
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        Converters = { new TolerantEnumConverterFactory() },
    };

    public static AppSettings Load(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new AppSettings();
        }

        try
        {
            return Tidy(JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings());
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    public static string ToJson(AppSettings settings) => JsonSerializer.Serialize(settings, JsonOptions);

    /// <summary>Fixes what a hand-edited or older file can hold, one setting at a time, keeping the rest.</summary>
    private static AppSettings Tidy(AppSettings settings)
    {
        var defaultFolder = string.IsNullOrWhiteSpace(settings.DefaultFolder) ? null : settings.DefaultFolder;
        return settings with
        {
            ResultsFolder = string.IsNullOrWhiteSpace(settings.ResultsFolder) ? null : settings.ResultsFolder,
            NeverScan = FolderList(settings.NeverScan),
            MineFolders = FolderList(settings.MineFolders),
            DefaultFolder = defaultFolder,

            // "Move to another folder" with no folder can't be the starting choice; the folder is kept when there is one.
            DefaultDestination = defaultFolder is null ? CleanupDestination.RecycleBin : settings.DefaultDestination,
        };
    }

    /// <summary>Trimmed, without blanks or repeats. E:\Raw and e:\raw\ are one folder; the first spelling is kept.</summary>
    private static IReadOnlyList<string> FolderList(IReadOnlyList<string?>? folders)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var kept = new List<string>();
        foreach (var folder in folders ?? [])
        {
            var trimmed = folder?.Trim();
            if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed.TrimEnd(WinPath.Separator, '/')))
            {
                kept.Add(trimmed);
            }
        }

        // An empty list is always the same shared one, so settings with no folders compare equal.
        return kept.Count == 0 ? [] : kept.ToArray();
    }
}
