using ByteBough.Core.Scans;

namespace ByteBough.App.Services;

/// <summary>
/// Keeps Home's "Recent scans" in %LOCALAPPDATA%\ByteBough\recent-scans.json, ByteBough's own file.
/// Losing it is harmless, so read and write problems are ignored rather than shown.
/// </summary>
public sealed class RecentScansStore
{
    private readonly string _file = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ByteBough", "recent-scans.json");

    private RecentScansList? _list;

    public IReadOnlyList<RecentScan> Items => List.Items;

    private RecentScansList List => _list ??= Load();

    /// <summary>Adds a finished scan and saves. Returns the entries that dropped off the list.</summary>
    public IReadOnlyList<RecentScan> Add(RecentScan scan)
    {
        var dropped = List.Add(scan);
        Save();
        return dropped;
    }

    private RecentScansList Load()
    {
        try
        {
            return RecentScansList.Load(File.Exists(_file) ? File.ReadAllText(_file) : "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return RecentScansList.Load("");
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);

            // Write a new file, then swap it in, so a crash mid-write never leaves half a file behind.
            var temp = _file + ".tmp";
            File.WriteAllText(temp, List.ToJson());
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The list just won't survive a restart.
        }
    }
}
