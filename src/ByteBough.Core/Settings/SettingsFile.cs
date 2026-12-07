using System.Text.Json;
using System.Text.Json.Serialization;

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
    };

    public static AppSettings Load(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new AppSettings();
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            return string.IsNullOrWhiteSpace(settings.ResultsFolder) ? settings with { ResultsFolder = null } : settings;
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    public static string ToJson(AppSettings settings) => JsonSerializer.Serialize(settings, JsonOptions);
}
