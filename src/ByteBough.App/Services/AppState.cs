using System.Runtime.CompilerServices;
using ByteBough.Core.Drives;
using ByteBough.Core.Scanning;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ByteBough.App.Services;

/// <summary>What the user asked to scan, and which drive it's on (null for a network folder).</summary>
public sealed record ScanTarget(string Path, DriveSummary? Drive);

/// <summary>
/// State shared between screens while the app runs: the scan being shown, the scan about to start,
/// and every scan finished in this session (so Home can offer "Open results").
/// </summary>
public sealed partial class AppState : ObservableObject
{
    private readonly Dictionary<string, ScanSession> _results = new(StringComparer.OrdinalIgnoreCase);

    // Kept as long as the scan is: a scan nobody holds any more takes its suggestions with it.
    private readonly ConditionalWeakTable<ScanSession, ScanSuggestions> _suggestions = new();

    /// <summary>Suggestions changed a scan's labels; Explorer redraws its chips.</summary>
    public event Action<ScanSession>? LabelsChanged;

    /// <summary>The scan Explorer shows.</summary>
    [ObservableProperty]
    public partial ScanSession? CurrentSession { get; set; }

    /// <summary>Set by Home just before it opens the Scanning screen.</summary>
    public ScanTarget? PendingScan { get; set; }

    public ScanSession? FindResults(string path) => _results.GetValueOrDefault(Key(path));

    public void KeepResults(ScanSession session) => _results[Key(session.Request.RootPath)] = session;

    /// <summary>The suggestions for <paramref name="session"/>, created empty the first time.</summary>
    public ScanSuggestions SuggestionsFor(ScanSession session) => _suggestions.GetValue(session, _ => new ScanSuggestions());

    public void NotifyLabelsChanged(ScanSession session) => LabelsChanged?.Invoke(session);

    private static string Key(string path) => path.Length > 3 ? path.TrimEnd('\\') : path;
}
