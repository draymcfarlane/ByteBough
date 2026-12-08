using System.Collections.ObjectModel;
using ByteBough.App.Services;
using ByteBough.Core.Drives;
using ByteBough.Core.Paths;
using ByteBough.Core.Scans;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>Home: pick a drive or a folder to scan, or reopen a recent scan.</summary>
public sealed partial class HomeViewModel(
    IDriveProvider driveProvider,
    ScanResultsStore results,
    ScanService scanService,
    AppState appState,
    NavigationService navigation,
    IFolderPicker folderPicker,
    SettingsService settings) : ObservableObject
{
    private bool _loading;

    public ObservableCollection<DriveCardViewModel> Drives { get; } = [];

    public ObservableCollection<RecentScanViewModel> RecentScans { get; } = [];

    [ObservableProperty]
    public partial bool HasRecentScans { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingDrives { get; set; }

    /// <summary>True while a saved scan is being read from disk.</summary>
    [ObservableProperty]
    public partial bool IsOpeningResults { get; set; }

    /// <summary>The Fast scan setting (the same one as on Settings). Saved as soon as it changes.</summary>
    [ObservableProperty]
    public partial bool FastScan { get; set; }

    public async Task LoadAsync()
    {
        _loading = true;
        FastScan = settings.Current.FastScan;
        _loading = false;

        // Checking that each saved file still exists touches the disk, so do it off the UI thread.
        var recent = await Task.Run(() => results.Recent
            .Select(scan => (Scan: scan, HasFile: scan.ResultFile is { } file && File.Exists(file)))
            .ToList());

        RecentScans.Clear();
        foreach (var (scan, hasFile) in recent)
        {
            var canOpen = hasFile || appState.FindResults(scan.Path) is not null;
            RecentScans.Add(new RecentScanViewModel(scan, canOpen, OpenRecent));
        }

        HasRecentScans = RecentScans.Count > 0;

        IsLoadingDrives = true;
        try
        {
            // Asking a sleeping hard drive what it is can take a moment, so do it off the UI thread.
            var drives = await Task.Run(driveProvider.GetDrives);
            Drives.Clear();
            foreach (var drive in drives)
            {
                Drives.Add(new DriveCardViewModel(drive, card => StartScan(card.Drive.Root)));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // No drive cards; "Scan a folder…" still works.
        }
        finally
        {
            IsLoadingDrives = false;
        }
    }

    [RelayCommand]
    private async Task ScanFolderAsync()
    {
        if (await folderPicker.PickFolderAsync() is { } folder)
        {
            StartScan(folder);
        }
    }

    private async void OpenRecent(RecentScanViewModel item)
    {
        if (IsOpeningResults)
        {
            return;
        }

        // Results from this run are still in memory; otherwise read the saved file.
        var session = appState.FindResults(item.Path);
        if (session is null && item.Scan.ResultFile is not null)
        {
            IsOpeningResults = true;
            try
            {
                session = await scanService.OpenSavedAsync(item.Scan);
            }
            catch (Exception)
            {
                // Labeling the saved tree failed (for example, the installed-apps list couldn't be read): scan again below.
                session = null;
            }
            finally
            {
                IsOpeningResults = false;
            }

            if (session is not null)
            {
                appState.KeepResults(session);
            }
        }

        if (session is not null)
        {
            appState.CurrentSession = session;
            navigation.Navigate(PageKeys.Explorer);
        }
        else
        {
            // No results to show (summary only, or the file is gone or damaged): scan it again.
            StartScan(item.Path);
        }
    }

    private void StartScan(string path)
    {
        var drive = Drives.Select(d => d.Drive).FirstOrDefault(d => WinPath.IsSameOrUnder(path, d.Root));
        appState.PendingScan = new ScanTarget(path, drive);
        navigation.Navigate(PageKeys.Scanning);
    }

    partial void OnFastScanChanged(bool value)
    {
        if (!_loading)
        {
            settings.Save(settings.Current with { FastScan = value });
        }
    }
}
