using ByteBough.Core.Apps;
using ByteBough.Core.Scanning;
using ByteBough.Core.Suggestions;
using ByteBough.Windows.Folders;

namespace ByteBough.App.Services;

/// <summary>
/// Builds each scan's suggestions and runs the duplicate search. Everything heavy runs in the background;
/// the results are stored and the labels put on from the UI thread, so call these from the UI thread.
/// Suggestions only read the scan and the files; nothing here changes a file.
/// </summary>
public sealed class SuggestionsService(
    AppState appState,
    KnownFoldersProvider knownFolders,
    IInstalledAppsProvider installedApps,
    IFileContents contents)
{
    /// <summary>
    /// Builds the groups (with the duplicates, once they're known) and puts the new labels on Explorer's
    /// items. Right after a scan this is the quick build: caches, versions, old downloads, largest files.
    /// </summary>
    public async Task RefreshAsync(ScanSession session)
    {
        var state = appState.SuggestionsFor(session);
        var duplicates = state.Duplicates;
        var result = await Task.Run(() =>
            SuggestionsBuilder.Build(session.Root, new SuggestionInputs(knownFolders.Get(), installedApps.GetInstalledApps(),
                DateTime.UtcNow, LastAccessTracking.IsTracked(), duplicates)));

        if (!ReferenceEquals(duplicates, state.Duplicates))
        {
            return; // a newer build with the duplicates is on its way
        }

        state.Result = result;
        SuggestionLabels.Apply(result);
        state.RaiseChanged();
        appState.NotifyLabelsChanged(session);
    }

    /// <summary>Hashes your files to find exact copies, reporting progress. Stop it with <see cref="StopDuplicateSearch"/>.</summary>
    public async Task FindDuplicatesAsync(ScanSession session)
    {
        var state = appState.SuggestionsFor(session);
        if (state.DuplicateSearch is DuplicateSearchState.Running or DuplicateSearchState.Finished)
        {
            return;
        }

        using var cancel = new CancellationTokenSource();
        state.DuplicateCancel = cancel;
        state.DuplicateSearch = DuplicateSearchState.Running;
        state.DuplicateProgress = default;
        state.RaiseChanged();

        var progress = new Progress<DuplicateProgress>(p =>
        {
            if (state.DuplicateSearch == DuplicateSearchState.Running)
            {
                state.DuplicateProgress = p;
                state.RaiseChanged();
            }
        });

        try
        {
            var finder = new DuplicateFinder(contents, await Task.Run(knownFolders.Get));
            state.Duplicates = await finder.FindAsync(session.Root, progress, cancel.Token);
            state.DuplicateSearch = DuplicateSearchState.Finished;
        }
        catch (Exception)
        {
            // Cancelled, or something went wrong reading: either way the card offers Look again.
            state.DuplicateSearch = DuplicateSearchState.Stopped;
            state.RaiseChanged();
            return;
        }
        finally
        {
            state.DuplicateCancel = null;
        }

        await RefreshAsync(session);
    }

    public void StopDuplicateSearch(ScanSession session) => appState.SuggestionsFor(session).DuplicateCancel?.Cancel();
}
