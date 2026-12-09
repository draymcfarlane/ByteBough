using System.Text.Json;
using System.Text.Json.Serialization;

namespace ByteBough.Core.Scans;

/// <summary>
/// The "Recent scans" list on Home: newest first, at most <see cref="MaxItems"/>, one entry per path.
/// Stored as a small JSON file in ByteBough's own folder.
/// </summary>
public sealed class RecentScansList
{
    public const int MaxItems = 10;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    private readonly List<RecentScan> _items;

    private RecentScansList(List<RecentScan> items) => _items = items;

    public IReadOnlyList<RecentScan> Items => _items;

    /// <summary>Reads the saved list. A missing or damaged file gives an empty list rather than an error.</summary>
    public static RecentScansList Load(string json)
    {
        try
        {
            var file = string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<StoredFile>(json, JsonOptions);
            var scans = (file?.Scans ?? [])
                .Where(s => s is not null && !string.IsNullOrWhiteSpace(s.Path))
                .Select(s => s with { ScannedUtc = DateTime.SpecifyKind(s.ScannedUtc, DateTimeKind.Utc) })
                .OrderByDescending(s => s.ScannedUtc)
                .DistinctBy(s => Key(s.Path), StringComparer.OrdinalIgnoreCase)
                .Take(MaxItems)
                .ToList();
            return new RecentScansList(scans);
        }
        catch (JsonException)
        {
            return new RecentScansList([]);
        }
    }

    public string ToJson() => JsonSerializer.Serialize(new StoredFile(1, _items), JsonOptions);

    /// <summary>
    /// Puts <paramref name="scan"/> in date order: first, unless it's results saved again after a clean-up. Returns the entries that left the list (an older scan of the same
    /// path, or the oldest when there are more than <see cref="MaxItems"/>), so their result files can go too.
    /// </summary>
    public IReadOnlyList<RecentScan> Add(RecentScan scan)
    {
        var dropped = _items.Where(s => string.Equals(Key(s.Path), Key(scan.Path), StringComparison.OrdinalIgnoreCase)).ToList();
        _items.RemoveAll(dropped.Contains);
        var at = _items.FindIndex(s => s.ScannedUtc <= scan.ScannedUtc);
        _items.Insert(at < 0 ? _items.Count : at, scan);

        while (_items.Count > MaxItems)
        {
            dropped.Add(_items[^1]);
            _items.RemoveAt(_items.Count - 1);
        }

        return dropped;
    }

    /// <summary>"C:\Users\you\" and "c:\users\you" are the same place; "C:\" stays as it is.</summary>
    private static string Key(string path) => path.Length > 3 ? path.TrimEnd('\\') : path;

    private sealed record StoredFile(int Version, IReadOnlyList<RecentScan>? Scans);
}
