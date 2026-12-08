using ByteBough.App.Services;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Formatting;
using ByteBough.Core.Scans;
using ByteBough.Core.Settings;
using ByteBough.Windows.Folders;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.ViewModels;

/// <summary>
/// Settings: Scanning (fast scan, folders never to scan), Scan results (what to save and where), Clean-up (where
/// items go by default), Labels (folders marked as yours), Updates and Appearance (the theme).
/// </summary>
public sealed partial class SettingsViewModel(
    SettingsService settings,
    ScanResultsStore results,
    FolderLocationInfo locations,
    IFolderPicker folderPicker,
    UpdateViewModel updates,
    ThemeService theme) : ObservableObject
{
    public const string CloudWarning = "This folder syncs to the cloud, so your file and folder names would leave this PC.";
    public const string NetworkError = "ByteBough can't save results to a network folder. Pick a folder on this PC.";

    private bool _loading;

    /// <summary>Read the drive's file index (asks for admin) instead of listing folders one by one.</summary>
    [ObservableProperty]
    public partial bool FastScan { get; set; }

    /// <summary>"Never scan these folders": listed by a scan, never read.</summary>
    public FolderListViewModel NeverScan => field ??= new(folderPicker,
        () => settings.Current.NeverScan, list => settings.Save(settings.Current with { NeverScan = list }));

    /// <summary>Folders marked as yours (Labels): they and everything in them are labeled Your files.</summary>
    public FolderListViewModel MineFolders => field ??= new(folderPicker,
        () => settings.Current.MineFolders, list => settings.Save(settings.Current with { MineFolders = list }));

    /// <summary>On: whole scans are saved and reopen without scanning. Off: only a summary is kept.</summary>
    [ObservableProperty]
    public partial bool SaveFullResults { get; set; }

    [ObservableProperty]
    public partial string ResultsFolder { get; set; } = "";

    /// <summary>Ask GitHub for a newer version when ByteBough starts and every 6 hours.</summary>
    [ObservableProperty]
    public partial bool CheckForUpdates { get; set; }

    /// <summary>Where the review dialog starts. "A folder" can be picked only once a folder has been chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDefaultRecycleBin), nameof(IsDefaultFolder))]
    public partial CleanupDestination DefaultDestination { get; set; }

    public bool IsDefaultRecycleBin
    {
        get => DefaultDestination == CleanupDestination.RecycleBin;
        set
        {
            if (value)
            {
                DefaultDestination = CleanupDestination.RecycleBin;
            }
        }
    }

    public bool IsDefaultFolder
    {
        get => DefaultDestination == CleanupDestination.Folder;
        set
        {
            if (value)
            {
                DefaultDestination = CleanupDestination.Folder;
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDefaultFolder), nameof(DefaultFolderText), nameof(DefaultFolderButtonText))]
    public partial string? DefaultFolder { get; private set; }

    public bool HasDefaultFolder => DefaultFolder is not null;

    public string DefaultFolderText => DefaultFolder ?? "No folder chosen";

    public string DefaultFolderButtonText => DefaultFolder is null ? "Choose…" : "Change…";

    /// <summary>Leave items too big for the Recycle Bin out of a clean-up up front, instead of warning about each one.</summary>
    [ObservableProperty]
    public partial bool SkipTooBig { get; set; }

    /// <summary>The version, "Check for updates" and its status line.</summary>
    public UpdateViewModel Updates => updates;

    /// <summary>Appearance: System follows Windows' light or dark mode; Dark and Light stay put. Switches at once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsThemeSystem), nameof(IsThemeDark), nameof(IsThemeLight))]
    public partial ThemeChoice Theme { get; set; }

    public bool IsThemeSystem => Theme == ThemeChoice.System;

    public bool IsThemeDark => Theme == ThemeChoice.Dark;

    public bool IsThemeLight => Theme == ThemeChoice.Light;

    /// <summary>"Saved results use 140 MB".</summary>
    [ObservableProperty]
    public partial string SavedText { get; set; } = "";

    [ObservableProperty]
    public partial bool HasMessage { get; set; }

    [ObservableProperty]
    public partial string MessageText { get; set; } = "";

    [ObservableProperty]
    public partial InfoBarSeverity MessageSeverity { get; set; }

    public async Task LoadAsync()
    {
        var current = settings.Current;
        _loading = true;
        FastScan = current.FastScan;
        SaveFullResults = current.SaveFullResults;
        CheckForUpdates = current.CheckForUpdates;
        DefaultFolder = current.DefaultFolder;
        DefaultDestination = current.DefaultDestination;
        SkipTooBig = current.SkipTooBigForRecycleBin;
        Theme = current.Theme;
        NeverScan.Load();
        MineFolders.Load();
        _loading = false;

        var folder = current.ResultsFolder ?? results.DefaultResultsFolder;
        ResultsFolder = folder;

        // Both touch the disk, so neither runs on the UI thread.
        var (problem, savedBytes) = await Task.Run(() => (Check(folder), results.SavedBytes()));
        ShowProblem(problem);
        SavedText = savedBytes > 0 ? $"Saved results use {ByteSize.Format(savedBytes)}" : "No saved results yet";
    }

    partial void OnFastScanChanged(bool value)
    {
        if (!_loading)
        {
            settings.Save(settings.Current with { FastScan = value });
        }
    }

    partial void OnSaveFullResultsChanged(bool value)
    {
        if (!_loading)
        {
            settings.Save(settings.Current with { SaveFullResults = value });
        }
    }

    partial void OnCheckForUpdatesChanged(bool value)
    {
        if (!_loading)
        {
            settings.Save(settings.Current with { CheckForUpdates = value });
        }
    }

    partial void OnDefaultDestinationChanged(CleanupDestination value)
    {
        if (!_loading)
        {
            settings.Save(settings.Current with { DefaultDestination = value });
        }
    }

    partial void OnSkipTooBigChanged(bool value)
    {
        if (!_loading)
        {
            settings.Save(settings.Current with { SkipTooBigForRecycleBin = value });
        }
    }

    partial void OnThemeChanged(ThemeChoice value)
    {
        if (!_loading)
        {
            settings.Save(settings.Current with { Theme = value });
            theme.Apply(value);
        }
    }

    /// <summary>Appearance's System, Dark and Light buttons. The parameter is the button's name.</summary>
    [RelayCommand]
    private void ChooseTheme(string choice)
    {
        Theme = Enum.Parse<ThemeChoice>(choice);

        // A click on the button that's already on turns it off; turn it back on, as a radio button would stay.
        OnPropertyChanged(nameof(IsThemeSystem));
        OnPropertyChanged(nameof(IsThemeDark));
        OnPropertyChanged(nameof(IsThemeLight));
    }

    /// <summary>
    /// Change… next to "A folder": choosing one also makes it the default. Whether it suits a clean-up (room, not
    /// inside what's moving) depends on the items, so the review dialog checks it each time, as for any folder.
    /// </summary>
    [RelayCommand]
    private async Task ChangeDefaultFolderAsync()
    {
        if (await folderPicker.PickFolderAsync() is not { } folder)
        {
            return;
        }

        settings.Save(settings.Current with { DefaultFolder = folder });
        DefaultFolder = folder;
        DefaultDestination = CleanupDestination.Folder;
    }

    [RelayCommand]
    private async Task ChangeFolderAsync()
    {
        if (await folderPicker.PickFolderAsync() is not { } folder)
        {
            return;
        }

        var problem = await Task.Run(() => Check(folder));
        if (problem == SaveFolderProblem.NetworkFolder)
        {
            // Refused: keep the folder that was there.
            ShowProblem(problem);
            return;
        }

        // Picking ByteBough's own folder again goes back to "the default", so it follows %LOCALAPPDATA%.
        var isDefault = string.Equals(Path.GetFullPath(folder).TrimEnd('\\'),
            Path.GetFullPath(results.DefaultResultsFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        settings.Save(settings.Current with { ResultsFolder = isDefault ? null : folder });
        ResultsFolder = folder;
        ShowProblem(problem);
    }

    private SaveFolderProblem Check(string folder) =>
        SaveFolderCheck.Check(folder, locations.CloudRoots(), locations.IsNetworkDrive(folder));

    private void ShowProblem(SaveFolderProblem problem)
    {
        (HasMessage, MessageText, MessageSeverity) = problem switch
        {
            SaveFolderProblem.NetworkFolder => (true, NetworkError, InfoBarSeverity.Error),
            SaveFolderProblem.CloudSynced => (true, CloudWarning, InfoBarSeverity.Warning),
            _ => (false, "", InfoBarSeverity.Informational),
        };
    }
}
