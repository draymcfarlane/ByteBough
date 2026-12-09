using System.Runtime.CompilerServices;
using ByteBough.Core.Drives;
using ByteBough.Core.Scanning;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ByteBough.App.Services;

/// <summary>What the user asked to scan, and which drive it's on (null for a network folder).</summary>
public sealed record ScanTarget(string Path, DriveSummary? Drive);

/// <summary>
/// State shared between screens while the app runs: the scan being shown and the scan about to start.
/// Only the scan on screen stays in memory; Home reopens others from their saved results.
/// </summary>
public sealed partial class AppState : ObservableObject
{
    // Kept as long as the scan is: a scan nobody holds any more takes its suggestions with it.
    private readonly ConditionalWeakTable<ScanSession, ScanSuggestions> _suggestions = new();

    /// <summary>Suggestions changed a scan's labels; Explorer redraws its chips.</summary>
    public event Action<ScanSession>? LabelsChanged;

    /// <summary>The scan Explorer shows.</summary>
    [ObservableProperty]
    public partial ScanSession? CurrentSession { get; set; }

    /// <summary>Set by Home just before it opens the Scanning screen.</summary>
    public ScanTarget? PendingScan { get; set; }

    // The scan that was on screen is garbage now. A whole drive's tree is hundreds of MB, and the garbage
    // collector might not look at it again for a long while, so ask for one full collection once the
    // screens have let go of it. Aggressive also hands the freed memory back to Windows.
    partial void OnCurrentSessionChanged(ScanSession? oldValue, ScanSession? newValue)
    {
        if (oldValue is not null && !ReferenceEquals(oldValue, newValue))
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            });
        }
    }

    /// <summary>The scan on screen, if it's of <paramref name="path"/> and has finished.</summary>
    public ScanSession? FindResults(string path) =>
        CurrentSession is { Completion.IsCompleted: true } session
        && string.Equals(Key(session.Request.RootPath), Key(path), StringComparison.OrdinalIgnoreCase)
            ? session
            : null;

    /// <summary>The suggestions for <paramref name="session"/>, created empty the first time.</summary>
    public ScanSuggestions SuggestionsFor(ScanSession session) => _suggestions.GetValue(session, _ => new ScanSuggestions());

    public void NotifyLabelsChanged(ScanSession session) => LabelsChanged?.Invoke(session);

    private static string Key(string path) => path.Length > 3 ? path.TrimEnd('\\') : path;
}
