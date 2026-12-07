using ByteBough.Core.Settings;

namespace ByteBough.App.Services;

/// <summary>
/// The user's settings, kept in %LOCALAPPDATA%\ByteBough\settings.json (always there, whatever folder results go to).
/// A missing or damaged file gives the defaults; a failed save just means the change lasts until ByteBough closes.
/// </summary>
public sealed class SettingsService
{
    /// <summary>ByteBough's own folder: settings, the recent-scans list and, by default, saved results.</summary>
    public static readonly string AppDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ByteBough");

    private readonly string _file = Path.Combine(AppDataFolder, "settings.json");
    private AppSettings? _current;

    public AppSettings Current => _current ??= Load();

    public void Save(AppSettings settings)
    {
        _current = settings;
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            var temp = _file + ".tmp";
            File.WriteAllText(temp, SettingsFile.ToJson(settings));
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept for this run only.
        }
    }

    private AppSettings Load()
    {
        try
        {
            return SettingsFile.Load(File.Exists(_file) ? File.ReadAllText(_file) : "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }
}
