using System.Collections.ObjectModel;
using ByteBough.App.Services;
using ByteBough.Core.Drives;
using ByteBough.Core.Paths;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>Home: pick a drive or a folder to scan, or reopen a recent scan.</summary>
public sealed partial class HomeViewModel(
    IDriveProvider driveProvider,
    RecentScansStore recentScans,
    AppState appState,
    NavigationService navigation,
    IFolderPicker folderPicker) : ObservableObject
{
    public ObservableCollection<DriveCardViewModel> Drives { get; } = [];

    public ObservableCollection<RecentScanViewModel> RecentScans { get; } = [];

    [ObservableProperty]
    public partial bool HasRecentScans { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingDrives { get; set; }

    public async Task LoadAsync()
    {
        RecentScans.Clear();
        foreach (var scan in recentScans.Items)
        {
            RecentScans.Add(new RecentScanViewModel(scan, appState.FindResults(scan.Path) is not null, OpenRecent));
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

    private void OpenRecent(RecentScanViewModel item)
    {
        if (appState.FindResults(item.Path) is { } session)
        {
            appState.CurrentSession = session;
            navigation.Navigate(PageKeys.Explorer);
        }
        else
        {
            StartScan(item.Path);
        }
    }

    private void StartScan(string path)
    {
        var drive = Drives.Select(d => d.Drive).FirstOrDefault(d => WinPath.IsSameOrUnder(path, d.Root));
        appState.PendingScan = new ScanTarget(path, drive);
        navigation.Navigate(PageKeys.Scanning);
    }
}
