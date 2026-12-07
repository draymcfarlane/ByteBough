using ByteBough.Core.Apps;
using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Windows.Folders;

namespace ByteBough.App.Services;

/// <summary>
/// Starts scans and keeps their results. One scan runs at a time: starting another cancels the first.
/// The scan carries on if the user leaves the Scanning screen, and is still kept when it finishes.
/// Scanning only reads the drive.
/// </summary>
public sealed class ScanService(
    IFileSystemScanner scanner,
    KnownFoldersProvider knownFolders,
    IInstalledAppsProvider installedApps,
    AppState appState,
    RecentScansStore recentScans)
{
    private CancellationTokenSource? _cancel;

    /// <summary>The scan running now, or null.</summary>
    public ScanSession? Running { get; private set; }

    /// <summary>Starts scanning <paramref name="target"/>. Call on the UI thread.</summary>
    public async Task<ScanSession> StartAsync(ScanTarget target)
    {
        Cancel();
        var cancel = new CancellationTokenSource();
        _cancel = cancel;

        try
        {
            // The labels need the installed-apps list from the registry, which takes a moment; keep the window responsive.
            var labeler = await Task.Run(BuildLabeler);
            var session = scanner.Start(ScanRequest.For(target.Path, target.Drive), labeler, cancel.Token);
            Running = session;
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

    private LabelEngine BuildLabeler() =>
        new(RuleSet.LoadBuiltIn(), knownFolders.Get(), installedApps.GetInstalledApps());

    private async Task KeepWhenDoneAsync(ScanSession session, CancellationTokenSource cancel)
    {
        try
        {
            var outcome = await session.Completion;
            appState.KeepResults(session);
            if (outcome == ScanOutcome.Completed)
            {
                recentScans.Add(new RecentScan(session.Request.RootPath, DateTime.UtcNow,
                    session.Root.SizeOnDisk, session.Root.FileCount));
            }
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
