using ByteBough.Core.Apps;
using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Windows.Folders;
using ByteBough.Windows.Scanning;

namespace ByteBough.App.Services;

/// <summary>
/// Starts scans, keeps their results and reopens saved ones. One scan runs at a time: starting another
/// cancels the first. The scan carries on if the user leaves the Scanning screen, and is still kept when
/// it finishes. Scanning only reads the drive; the only files written are ByteBough's own results.
/// Fast scan (a setting) reads the drive's index instead, through an admin helper.
/// </summary>
public sealed class ScanService(
    StandardScanner standardScanner,
    FastScanner fastScanner,
    KnownFoldersProvider knownFolders,
    IInstalledAppsProvider installedApps,
    AppState appState,
    ScanResultsStore results,
    SettingsService settings,
    SuggestionsService suggestions)
{
    private CancellationTokenSource? _cancel;

    /// <summary>The scan running now, or null.</summary>
    public ScanSession? Running { get; private set; }

    /// <summary>
    /// True when the running scan tries fast scan first (the setting is on and it's a drive, not a network folder).
    /// Until the scan has chosen, the Scanning screen shows "Reading C:'s file index…".
    /// </summary>
    public bool RunningTriesFast { get; private set; }

    /// <summary>Starts scanning <paramref name="target"/>. Call on the UI thread.</summary>
    public async Task<ScanSession> StartAsync(ScanTarget target)
    {
        Cancel();
        var cancel = new CancellationTokenSource();
        _cancel = cancel;

        try
        {
            // The labels need the installed-apps list from the registry, which takes a moment; keep the window responsive.
            var mineFolders = settings.Current.MineFolders;
            var labeler = await Task.Run(() => BuildLabeler(mineFolders));
            var tryFast = settings.Current.FastScan && target.Drive is not null;
            IFileSystemScanner scanner = tryFast ? fastScanner : standardScanner;
            var request = ScanRequest.For(target.Path, target.Drive) with { NeverScan = settings.Current.NeverScan };
            var session = scanner.Start(request, labeler, cancel.Token);
            Running = session;
            RunningTriesFast = tryFast;
            appState.CurrentSession = session;
            _ = KeepWhenDoneAsync(session, cancel);
            return session;
        }
        catch
        {
            Forget(cancel);
            throw;
        }
    }

    /// <summary>Stops the running scan. What it found so far is kept.</summary>
    public void Cancel() => _cancel?.Cancel();

    /// <summary>
    /// Reads a recent scan's saved results and labels them with today's rules. Null when there's no saved
    /// file or it can't be read. Call on the UI thread; the work happens in the background.
    /// </summary>
    public async Task<ScanSession?> OpenSavedAsync(RecentScan scan)
    {
        var mineFolders = settings.Current.MineFolders;
        var session = await Task.Run(() =>
        {
            if (results.Open(scan) is not { } saved)
            {
                return null;
            }

            TreeLabeler.Apply(saved.Root, BuildLabeler(mineFolders));
            var request = new ScanRequest(saved.Header.RootPath, saved.Header.ExpectedBytes, MaxParallelism: 1);
            return ScanSession.FromSaved(request, saved.Root, saved.Header.Outcome);
        });

        if (session is not null)
        {
            _ = suggestions.RefreshAsync(session);
        }

        return session;
    }

    /// <summary>The labeler for a scan. <paramref name="mineFolders"/> are the folders marked as yours in Settings → Labels.</summary>
    private LabelEngine BuildLabeler(IReadOnlyList<string> mineFolders) =>
        new(RuleSet.LoadBuiltIn(), knownFolders.Get(), installedApps.GetInstalledApps(), mineFolders);

    private async Task KeepWhenDoneAsync(ScanSession session, CancellationTokenSource cancel)
    {
        try
        {
            var outcome = await session.Completion;
            appState.KeepResults(session);

            // The quick suggestions (everything but duplicates) and their Explorer labels, right away (call 13).
            _ = suggestions.RefreshAsync(session);

            // Saving a whole drive takes a moment, so it happens in the background. Settings are read here,
            // on the UI thread, so a change made while saving applies to the next scan.
            var header = new ScanResultHeader(ScanResultFile.CurrentVersion, session.Request.RootPath, DateTime.UtcNow,
                session.Request.ExpectedBytes, outcome);
            var current = settings.Current;
            await Task.Run(() => results.Record(header, session.Root, current));
        }
        catch (Exception)
        {
            // The scan failed. The Scanning screen shows the error; there's nothing worth keeping.
        }
        finally
        {
            if (Running == session)
            {
                Running = null;
            }

            Forget(cancel);
        }
    }

    private void Forget(CancellationTokenSource cancel)
    {
        if (_cancel == cancel)
        {
            _cancel = null;
        }

        cancel.Dispose();
    }
}
