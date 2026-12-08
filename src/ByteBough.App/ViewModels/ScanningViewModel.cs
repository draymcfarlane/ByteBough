using System.Collections.ObjectModel;
using ByteBough.App.Services;
using ByteBough.Core.Formatting;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace ByteBough.App.ViewModels;

/// <summary>
/// Scanning: live progress while a scan runs. A timer asks the scan for a snapshot every 150 ms
/// (the scan never calls the screen), and the screen moves to Explorer when the scan ends.
/// </summary>
public sealed partial class ScanningViewModel(ScanService scans, AppState appState, NavigationService navigation)
    : ObservableObject
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(150);
    private const int BiggestCount = 5;

    private ScanSession? _session;
    private DispatcherQueueTimer? _timer;
    private bool _isShowing;
    private bool _triesFast;
    private string _driveText = ""; // " · C: Windows" for a drive

    [ObservableProperty]
    public partial string ModeText { get; set; } = "Standard scan";

    [ObservableProperty]
    public partial string Title { get; set; } = "Scanning";

    /// <summary>Whole-drive scans show a percentage; folder scans show a moving bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFolderScan))]
    public partial bool IsWholeDrive { get; set; }

    public bool IsFolderScan => !IsWholeDrive;

    [ObservableProperty]
    public partial GridLength DoneWidth { get; set; } = new(0, GridUnitType.Star);

    [ObservableProperty]
    public partial GridLength LeftWidth { get; set; } = new(100, GridUnitType.Star);

    [ObservableProperty]
    public partial string ProgressText { get; set; } = "";

    [ObservableProperty]
    public partial string ElapsedText { get; set; } = "Elapsed 0:00";

    [ObservableProperty]
    public partial string FilesText { get; set; } = "0";

    [ObservableProperty]
    public partial string FoldersText { get; set; } = "0";

    [ObservableProperty]
    public partial string SizeText { get; set; } = "0 B";

    [ObservableProperty]
    public partial string LabeledText { get; set; } = "0%";

    [ObservableProperty]
    public partial string CurrentPath { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; set; } = "";

    public bool HasError => ErrorText.Length > 0;

    /// <summary>Why the scan isn't fast, once it has chosen (no admin permission, not NTFS…). Empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMethodNote))]
    public partial string MethodNote { get; set; } = "";

    public bool HasMethodNote => MethodNote.Length > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    public partial bool IsRunning { get; set; }

    public ObservableCollection<BiggestRowViewModel> Biggest { get; } = [];

    /// <summary>Called when the screen opens: starts the scan Home asked for, then follows it to the end.</summary>
    public async Task ShowAsync()
    {
        _isShowing = true;

        if (appState.PendingScan is { } target)
        {
            appState.PendingScan = null;
            Describe(target);
            try
            {
                _session = await scans.StartAsync(target);
                _triesFast = scans.RunningTriesFast;
            }
            catch (Exception e)
            {
                ErrorText = "ByteBough couldn't start the scan: " + e.Message;
                return;
            }
        }
        else if (scans.Running is { } running)
        {
            _session = running;
            _triesFast = scans.RunningTriesFast;
            Describe(new ScanTarget(running.Request.RootPath, null));
            IsWholeDrive = running.Request.ExpectedBytes is not null;
        }
        else
        {
            NavigateSoon(PageKeys.Home); // nothing to show
            return;
        }

        await FollowAsync(_session);
    }

    /// <summary>Called when the screen closes. The scan itself keeps going.</summary>
    public void Hide()
    {
        _isShowing = false;
        _timer?.Stop();
    }

    [RelayCommand]
    private void ExploreResultsSoFar() => navigation.Navigate(PageKeys.Explorer);

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Cancel()
    {
        IsRunning = false;
        ProgressText = "Cancelling…";
        scans.Cancel();
    }

    private async Task FollowAsync(ScanSession session)
    {
        IsRunning = true;
        _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Interval = RefreshInterval;
        _timer.Tick += (_, _) => Refresh(finished: false);
        _timer.Start();
        Refresh(finished: false);

        ScanOutcome outcome;
        try
        {
            outcome = await session.Completion;
        }
        catch (Exception e)
        {
            _timer.Stop();
            IsRunning = false;
            Refresh(finished: false);
            ErrorText = "The scan stopped because of an error: " + e.Message;
            return;
        }

        _timer.Stop();
        IsRunning = false;
        Refresh(finished: outcome == ScanOutcome.Completed);

        // Completed or cancelled, Explorer shows what was found (Cancel keeps the partial results).
        if (_isShowing)
        {
            NavigateSoon(PageKeys.Explorer);
        }
    }

    /// <summary>
    /// Navigates once the current work on the UI thread is done. A navigation started while the Frame is
    /// still opening this screen (a scan that was already over) would otherwise run inside that navigation.
    /// </summary>
    private void NavigateSoon(string pageKey) =>
        DispatcherQueue.GetForCurrentThread().TryEnqueue(() => navigation.Navigate(pageKey));

    private void Describe(ScanTarget target)
    {
        var drive = target.Drive;
        _driveText = drive is null ? "" : $" · {drive.Root.TrimEnd('\\')} {drive.Name}";
        ModeText = "Standard scan" + _driveText;
        Title = "Scanning " + target.Path;
        IsWholeDrive = drive is not null && WinPath.IsDriveRoot(target.Path);
    }

    private void Refresh(bool finished)
    {
        if (_session is null)
        {
            return;
        }

        var progress = _session.GetProgress();

        // While a fast scan reads the drive's index it's "Fast scan"; once it has chosen, the scan says how it reads.
        var preparing = progress.IsPreparing && _triesFast;
        var fast = progress.IsPreparing ? _triesFast : _session.Method == ScanMethod.Fast;
        ModeText = (fast ? "Fast scan" : "Standard scan") + _driveText;
        MethodNote = progress.IsPreparing ? "" : _session.MethodNote ?? "";

        FilesText = CountFormat.Full(progress.Files);
        FoldersText = CountFormat.Full(progress.Folders);
        SizeText = ByteSize.Format(progress.BytesFound);
        LabeledText = progress.BytesFound > 0 ? $"{progress.LabeledBytes * 100 / progress.BytesFound}%" : "0%";
        CurrentPath = progress.CurrentPath;
        ElapsedText = "Elapsed " + ElapsedTime.Format(_session.Elapsed);

        if (IsWholeDrive && _session.Request.ExpectedBytes is { } expected)
        {
            int percent = finished ? 100 : ScanEta.Percent(progress.BytesFound, expected);
            DoneWidth = new GridLength(percent, GridUnitType.Star);
            LeftWidth = new GridLength(100 - percent, GridUnitType.Star);
            if (IsRunning)
            {
                var left = ScanEta.Estimate(progress.BytesFound, expected, _session.Elapsed);
                ProgressText = left is { } time ? $"{percent}% · {ScanEta.Describe(time)}" : $"{percent}%";
            }
            else if (finished)
            {
                ProgressText = "100%";
            }
        }
        else if (IsRunning)
        {
            ProgressText = "";
        }

        if (preparing && IsRunning)
        {
            ProgressText = FastScanWording.PreparingFor(Path.GetPathRoot(_session.Request.RootPath) ?? "");
        }

        UpdateBiggest(BiggestItems.Find(_session.Root, BiggestCount));
    }

    private void UpdateBiggest(IReadOnlyList<ScanNode> nodes)
    {
        while (Biggest.Count > nodes.Count)
        {
            Biggest.RemoveAt(Biggest.Count - 1);
        }

        while (Biggest.Count < nodes.Count)
        {
            Biggest.Add(new BiggestRowViewModel());
        }

        long biggestSize = nodes.Count > 0 ? nodes[0].SizeOnDisk : 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            Biggest[i].Show(nodes[i], biggestSize);
        }
    }
}
