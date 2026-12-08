using System.ComponentModel;
using System.Globalization;
using ByteBough.App.Services;
using ByteBough.Core.Formatting;
using ByteBough.Core.Updates;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace ByteBough.App.ViewModels;

/// <summary>One release's notes in the update dialog.</summary>
public sealed record ReleaseNoteRow(string Heading, string Text);

/// <summary>
/// Everything about updates, shared by the sidebar card, the "A new version is ready" dialog and Settings.
/// Checks 5 seconds after start and every 6 hours (when turned on), and always asks before installing.
/// </summary>
public sealed partial class UpdateViewModel(UpdateService updates, SettingsService settings, ScanService scans, CleanupService cleanups)
    : ObservableObject
{
    public static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    public const string UpToDateText = "ByteBough is up to date.";
    public const string DevelopmentBuildText = "This is a development build, so it doesn't update itself.";
    public const string ScanningText = "ByteBough is scanning. Stop the scan or let it finish, then try again.";
    public const string CleaningText = "ByteBough is cleaning up. Let it finish, then try again.";
    public const string SetupDidNotStartText = "Setup couldn't start, so nothing was installed. Try again.";

    private DispatcherQueueTimer? _firstCheck;
    private DispatcherQueueTimer? _laterChecks;
    private CancellationTokenSource? _download;
    private AppVersion? _putOff;
    private bool _checking;

    /// <summary>Asks the window to show the update dialog. True means "and start downloading straight away".</summary>
    public event EventHandler<bool>? DialogRequested;

    public string InstalledVersionText => "Version " + updates.Installed;

    /// <summary>"ByteBough 1.0.0", under Settings' Appearance (design 8).</summary>
    public string ProductVersionText => "ByteBough " + updates.Installed;

    /// <summary>False for a copy Setup didn't install: it gets "Open release page" instead of "Update now".</summary>
    public bool CanInstall => updates.InstallKind != InstallKind.NotInstalled;

    /// <summary>The update found by the last check, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpdateAvailable), nameof(CardText), nameof(IntroText), nameof(ReleasePage))]
    public partial UpdateOffer? Offer { get; private set; }

    public bool IsUpdateAvailable => Offer is not null;

    /// <summary>"v0.2.0 is ready to install".</summary>
    public string CardText => Offer is { } offer ? $"v{offer.Version} is ready to install" : "";

    /// <summary>"Version 0.2.0 is out. You have version 0.1.1."</summary>
    public string IntroText => Offer is { } offer ? $"Version {offer.Version} is out. You have version {updates.Installed}." : "";

    public Uri? ReleasePage => Offer?.ReleasePage;

    [ObservableProperty]
    public partial IReadOnlyList<ReleaseNoteRow> Notes { get; private set; } = [];

    /// <summary>The line under "Check for updates" in Settings.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCardButtons))]
    [NotifyCanExecuteChangedFor(nameof(CheckNowCommand))]
    public partial bool IsDownloading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCardButtons))]
    [NotifyCanExecuteChangedFor(nameof(CheckNowCommand))]
    public partial bool IsInstalling { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckNowCommand))]
    public partial bool IsChecking { get; private set; }

    public bool ShowCardButtons => !IsDownloading && !IsInstalling;

    [ObservableProperty]
    public partial double DownloadPercent { get; private set; }

    /// <summary>"Downloading… 23.4 MB of 68.4 MB".</summary>
    [ObservableProperty]
    public partial string DownloadText { get; private set; } = "";

    /// <summary>"34%", for the sidebar card.</summary>
    [ObservableProperty]
    public partial string PercentText { get; private set; } = "";

    [ObservableProperty]
    public partial bool HasError { get; private set; }

    [ObservableProperty]
    public partial string ErrorText { get; private set; } = "";

    /// <summary>
    /// The dialog's main button: "Update now", "Try again" or "Open release page". It's disabled, not hidden, while
    /// downloading and installing, so the buttons don't jump around.
    /// </summary>
    public string PrimaryButtonText => !CanInstall ? "Open release page" : HasError ? "Try again" : "Update now";

    public bool IsPrimaryButtonEnabled => !IsDownloading && !IsInstalling;

    /// <summary>"Later", "Cancel" while downloading, and nothing once Setup is starting.</summary>
    public string CloseButtonText => IsInstalling ? "" : IsDownloading ? "Cancel" : "Later";

    /// <summary>Starts the automatic checks. Called once, by the main window.</summary>
    public void Start(DispatcherQueue queue)
    {
        // Two timers: one for the first check, one every 6 hours after that. (Changing a running timer's
        // Interval only applies after its next tick, which made a second check 5 seconds after the first.)
        _firstCheck = queue.CreateTimer();
        _firstCheck.Interval = FirstCheckDelay;
        _firstCheck.IsRepeating = false;
        _firstCheck.Tick += async (_, _) => await CheckAsync(manual: false);
        _firstCheck.Start();

        _laterChecks = queue.CreateTimer();
        _laterChecks.Interval = CheckInterval;
        _laterChecks.IsRepeating = true;
        _laterChecks.Tick += async (_, _) => await CheckAsync(manual: false);
        _laterChecks.Start();
    }

    /// <summary>The window is showing the dialog: automatic checks don't ask for it again meanwhile.</summary>
    public bool IsDialogOpen { get; set; }

    [RelayCommand(CanExecute = nameof(CanCheckNow))]
    private Task CheckNowAsync() => CheckAsync(manual: true);

    private bool CanCheckNow() => !IsChecking && !IsDownloading && !IsInstalling;

    /// <summary>The card's "What's new".</summary>
    [RelayCommand]
    private void ShowWhatsNew() => DialogRequested?.Invoke(this, false);

    /// <summary>The card's "Update": the dialog, already downloading.</summary>
    [RelayCommand]
    private void UpdateFromCard() => DialogRequested?.Invoke(this, true);

    /// <summary>The dialog's main button: download, check and install, or open the release page.</summary>
    public async Task UpdateNowAsync()
    {
        if (Offer is not { } offer || IsDownloading || IsInstalling)
        {
            return;
        }

        if (!CanInstall)
        {
            await global::Windows.System.Launcher.LaunchUriAsync(offer.ReleasePage);
            return;
        }

        if (scans.Running is not null)
        {
            ShowError(ScanningText);
            return;
        }

        // Call 31: never install over files that are being moved.
        if (cleanups.IsRunning)
        {
            ShowError(CleaningText);
            return;
        }

        ClearError();
        using var cancel = new CancellationTokenSource();
        _download = cancel;
        IsDownloading = true;
        ShowProgress(new DownloadProgress(0, offer.InstallerSize));
        RefreshButtons();
        try
        {
            // Progress<T> made here, on the UI thread, reports back on the UI thread.
            var installer = await updates.DownloadAsync(offer, new Progress<DownloadProgress>(ShowProgress), cancel.Token);

            IsDownloading = false;
            IsInstalling = true;
            DownloadText = "Installing. ByteBough will close and open again in a moment.";
            RefreshButtons();

            updates.StartInstaller(installer);
            await Task.Delay(500); // long enough to read the line above
            Application.Current.Exit();
        }
        catch (OperationCanceledException)
        {
            // Cancelled: nothing was installed and the half-download is gone.
        }
        catch (UpdateDownloadException e)
        {
            ShowError(e.Message);
        }
        catch (Win32Exception)
        {
            ShowError(SetupDidNotStartText);
        }
        finally
        {
            _download = null;
            IsDownloading = false;
            IsInstalling = false;
            RefreshButtons();
        }
    }

    /// <summary>The dialog's "Cancel" while downloading.</summary>
    public void CancelDownload() => _download?.Cancel();

    /// <summary>The dialog closed without updating ("Later"): automatic checks keep quiet about this version.</summary>
    public void PutOff()
    {
        if (Offer is { } offer && !IsDownloading && !IsInstalling)
        {
            _putOff = offer.Version;
        }
    }

    private async Task CheckAsync(bool manual)
    {
        if (_checking || IsDownloading || IsInstalling || (!manual && !settings.Current.CheckForUpdates))
        {
            return;
        }

        _checking = true;
        IsChecking = true;
        if (manual)
        {
            StatusText = "Checking…";
        }

        try
        {
            var result = await updates.CheckAsync(CancellationToken.None);
            switch (result.Outcome)
            {
                case UpdateCheckOutcome.Available when result.Offer is { } offer:
                    ShowOffer(offer);
                    StatusText = $"Version {offer.Version} is available.";
                    if (!IsDialogOpen && UpdatePrompt.ShouldOpenDialog(offer.Version, _putOff, manual))
                    {
                        DialogRequested?.Invoke(this, false);
                    }

                    break;

                case UpdateCheckOutcome.UpToDate:
                    Offer = null;
                    StatusText = UpToDateText;
                    break;

                case UpdateCheckOutcome.DevelopmentBuild:
                    StatusText = DevelopmentBuildText;
                    break;

                default:
                    // An automatic check that fails stays quiet; one you asked for says so.
                    if (manual)
                    {
                        StatusText = result.Message ?? UpdateFinder.CheckFailedMessage;
                    }

                    break;
            }
        }
        finally
        {
            _checking = false;
            IsChecking = false;
        }
    }

    private void ShowOffer(UpdateOffer offer)
    {
        if (Offer?.Version != offer.Version)
        {
            ClearError();
        }

        Offer = offer;
        Notes = [.. offer.Notes.Select(n => new ReleaseNoteRow(
            "Version " + n.Version,
            n.Text.Length > 0 ? n.Text : "No notes for this version."))];
        RefreshButtons();
    }

    private void ShowProgress(DownloadProgress progress)
    {
        var total = Math.Max(progress.TotalBytes, 1);
        DownloadPercent = 100.0 * progress.BytesReceived / total;
        PercentText = DownloadPercent.ToString("0", CultureInfo.InvariantCulture) + "%";
        DownloadText = $"Downloading… {ByteSize.Format(progress.BytesReceived)} of {ByteSize.Format(progress.TotalBytes)}";
    }

    private void ShowError(string message)
    {
        ErrorText = message;
        HasError = true;
        RefreshButtons();
    }

    private void ClearError()
    {
        HasError = false;
        ErrorText = "";
    }

    private void RefreshButtons()
    {
        OnPropertyChanged(nameof(PrimaryButtonText));
        OnPropertyChanged(nameof(IsPrimaryButtonEnabled));
        OnPropertyChanged(nameof(CloseButtonText));
    }
}
