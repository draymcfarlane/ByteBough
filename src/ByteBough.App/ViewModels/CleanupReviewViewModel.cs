using System.Collections.ObjectModel;
using ByteBough.App.Services;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Formatting;
using ByteBough.Core.Scanning;
using ByteBough.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>One item in Step 1's list: ticked to start with, its size amber when it has a problem.</summary>
public sealed partial class CleanupItemRowViewModel(CleanupItem item, CleanupReviewViewModel owner) : ObservableObject
{
    public CleanupItem Item { get; } = item;

    public string Title => Item.Title;

    public string SizeText => ByteSize.Format(Item.Size);

    [ObservableProperty]
    public partial bool IsChecked { get; set; } = true;

    [ObservableProperty]
    public partial bool HasProblem { get; set; }

    partial void OnIsCheckedChanged(bool value) => owner.TicksChanged();
}

/// <summary>A warning under the list. An item's own problem has Skip it, which unticks the item.</summary>
public sealed partial class CleanupProblemViewModel(string text, CleanupItemRowViewModel? row)
{
    public string Text { get; } = text;

    public bool CanSkip => row is not null;

    public string SkipText => CleanupWording.SkipIt;

    [RelayCommand]
    private void Skip()
    {
        if (row is not null)
        {
            row.IsChecked = false;
        }
    }
}

public enum CleanupStep
{
    Review,
    Confirm,
    Running,
}

/// <summary>
/// The clean-up dialog (designs 5 and 5b): Step 1 reviews the items and where they go, Step 2 restates the exact
/// action, and only its "Yes" runs anything (safety rule 1). While it runs: "Moving 3 of 5 · npm cache" and Cancel.
/// </summary>
public sealed partial class CleanupReviewViewModel(CleanupService cleanups, IFolderPicker folderPicker) : ObservableObject
{
    private ScanSession? _session;
    private bool _skipTooBig = true;
    private IReadOnlyList<Precheck> _prechecks = [];
    private int _checks;
    private CancellationTokenSource? _cancel;

    public ObservableCollection<CleanupItemRowViewModel> Items { get; } = [];

    public ObservableCollection<CleanupProblemViewModel> Problems { get; } = [];

    /// <summary>The run ended: the dialog closes and the Result page opens.</summary>
    public event Action? Finished;

    /// <summary>What the run did; null until it has run.</summary>
    public CleanupReport? Report { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReview), nameof(IsConfirm), nameof(IsRunning))]
    public partial CleanupStep Step { get; private set; }

    public bool IsReview => Step == CleanupStep.Review;

    public bool IsConfirm => Step == CleanupStep.Confirm;

    public bool IsRunning => Step == CleanupStep.Running;

    [ObservableProperty]
    public partial string Step1Title { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRecycleBin), nameof(IsFolder))]
    public partial CleanupDestination Destination { get; private set; }

    public bool IsRecycleBin
    {
        get => Destination == CleanupDestination.RecycleBin;
        set
        {
            if (value)
            {
                Destination = CleanupDestination.RecycleBin;
            }
        }
    }

    public bool IsFolder
    {
        get => Destination == CleanupDestination.Folder;
        set
        {
            if (value)
            {
                Destination = CleanupDestination.Folder;
            }
        }
    }

    [ObservableProperty]
    public partial string? Folder { get; private set; }

    /// <summary>Why the dialog didn't start where Settings says: "Your default folder E:\Archive isn't available, …".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDestinationNote))]
    public partial string? DestinationNote { get; private set; }

    public bool HasDestinationNote => DestinationNote is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand))]
    public partial bool CanContinue { get; private set; }

    [ObservableProperty]
    public partial string ConfirmTitle { get; private set; } = "";

    [ObservableProperty]
    public partial string ConfirmBody { get; private set; } = "";

    [ObservableProperty]
    public partial string ConfirmButtonText { get; private set; } = "";

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = "";

    [ObservableProperty]
    public partial double ProgressPercent { get; private set; }

    [ObservableProperty]
    public partial bool IsCancelling { get; private set; }

    /// <summary>Shown under the progress when the window is closed during a clean-up: it waits for the clean-up.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWaitNote))]
    public partial string? WaitNote { get; private set; }

    public bool HasWaitNote => WaitNote is not null;

    public bool HasProblems => Problems.Count > 0;

    // Fixed wording from the designs.
    public string Step1Label => CleanupWording.Step1;

    public string Step1Hint => CleanupWording.Step1Hint;

    public string WhereTo => CleanupWording.WhereTo;

    public string RecycleBinChoice => CleanupWording.RecycleBinChoice;

    public string RecycleBinChoiceNote => CleanupWording.RecycleBinChoiceNote;

    public string FolderChoice => CleanupWording.FolderChoice;

    public string ChooseFolderText => CleanupWording.ChooseFolder;

    public string CancelText => CleanupWording.Cancel;

    public string ContinueText => CleanupWording.Continue;

    public string Step2Label => CleanupWording.Step2;

    public string ConfirmNote => CleanupWording.ConfirmNote;

    public string BackText => CleanupWording.Back;

    /// <summary>
    /// Fills Step 1 with the ticked items, all ticked, going where Settings says. A default folder that isn't there
    /// (an unplugged drive, say) starts on the Recycle Bin instead, with a note saying so.
    /// </summary>
    public async Task StartAsync(ScanSession session, IReadOnlyList<CleanupItem> items, AppSettings settings)
    {
        _session = session;
        _skipTooBig = settings.SkipTooBigForRecycleBin;
        foreach (var item in items)
        {
            Items.Add(new CleanupItemRowViewModel(item, this));
        }

        if (settings.DefaultDestination == CleanupDestination.Folder && settings.DefaultFolder is { } folder)
        {
            if (await FolderIsThereAsync(folder))
            {
                Folder = folder;
                Destination = CleanupDestination.Folder;
            }
            else
            {
                DestinationNote = CleanupWording.DefaultFolderMissing(folder);
            }
        }

        _ = RefreshAsync();
    }

    internal void TicksChanged() => _ = RefreshAsync();

    partial void OnDestinationChanged(CleanupDestination value) => _ = RefreshAsync();

    partial void OnFolderChanged(string? value) => _ = RefreshAsync();

    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        if (await folderPicker.PickFolderAsync() is { } folder)
        {
            Folder = folder;
            Destination = CleanupDestination.Folder;
            DestinationNote = null;
        }
    }

    /// <summary>Step 1's Continue: Step 2 restates exactly what will happen.</summary>
    [RelayCommand(CanExecute = nameof(CanContinue))]
    private void Continue()
    {
        var acting = CleanupPlanner.ToAct(Ticked(), _prechecks);
        ConfirmTitle = CleanupWording.ConfirmTitle(Destination, Folder, acting.Count, acting.Sum(i => i.Size));
        ConfirmBody = CleanupWording.ConfirmBody(Destination);
        ConfirmButtonText = CleanupWording.ConfirmButton(Destination);
        Step = CleanupStep.Confirm;
    }

    [RelayCommand]
    private void Back() => Step = CleanupStep.Review;

    /// <summary>Step 2's "Yes": the second confirmation. Only now does anything move.</summary>
    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (_session is null || Step != CleanupStep.Confirm)
        {
            return;
        }

        Step = CleanupStep.Running;
        ProgressText = "";
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        var progress = new Progress<CleanupProgress>(p =>
        {
            ProgressText = CleanupWording.Running(p);
            ProgressPercent = 100.0 * p.Fraction;
        });

        void OnCloseBlocked(object? sender, EventArgs e) => WaitNote = CleanupWording.StillCleaningUp;
        cleanups.CloseBlocked += OnCloseBlocked;
        try
        {
            Report = await cleanups.RunAsync(_session, Ticked(), _prechecks, Destination,
                Destination == CleanupDestination.Folder ? Folder : null, progress, cancel.Token);
        }
        catch (Exception e)
        {
            // Unexpected. Whatever finished is in the clean-up log; the Result page needs a finished run.
            Step = CleanupStep.Review;
            CanContinue = false;
            Problems.Clear();
            Problems.Add(new CleanupProblemViewModel($"The clean-up stopped because of an error: {e.Message}", null));
            OnPropertyChanged(nameof(HasProblems));
            return;
        }
        finally
        {
            _cancel = null;
            cleanups.CloseBlocked -= OnCloseBlocked;
        }

        Finished?.Invoke();
    }

    /// <summary>Cancel while it runs: stops before the next item. What's done stays done.</summary>
    public void CancelRun()
    {
        IsCancelling = true;
        _cancel?.Cancel();
    }

    private List<CleanupItem> Ticked() => [.. Items.Where(r => r.IsChecked).Select(r => r.Item)];

    /// <summary>Whether a folder is there. An unplugged network drive can take many seconds to say no, so after 2 it counts as missing.</summary>
    private static async Task<bool> FolderIsThereAsync(string folder)
    {
        var check = Task.Run(() => Directory.Exists(folder));
        return await Task.WhenAny(check, Task.Delay(TimeSpan.FromSeconds(2))) == check && await check;
    }

    /// <summary>
    /// Re-checks after every change (ticks, destination, folder): the title, each item's problem, and whether
    /// Continue can be pressed. Checks touch the disk, so they run in the background; a newer check wins.
    /// </summary>
    private async Task RefreshAsync()
    {
        var ticked = Ticked();

        // The last checks still hold for items they cover, so the title doesn't jump while the new ones run.
        Step1Title = CleanupPlanner.Step1Title(ticked, _prechecks);
        CanContinue = false;
        var check = ++_checks;
        var plan = new CleanupPlan(ticked, Destination, Destination == CleanupDestination.Folder ? Folder : null);

        IReadOnlyList<Precheck> prechecks;
        try
        {
            prechecks = await cleanups.CheckAsync(plan);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (check == _checks)
            {
                Problems.Clear();
                Problems.Add(new CleanupProblemViewModel($"ByteBough couldn't check the items: {e.Message}", null));
                OnPropertyChanged(nameof(HasProblems));
            }

            return;
        }

        if (check != _checks)
        {
            return;
        }

        _prechecks = prechecks;
        Step1Title = CleanupPlanner.Step1Title(ticked, prechecks);
        Problems.Clear();
        foreach (var row in Items)
        {
            row.HasProblem = prechecks.Any(p => ReferenceEquals(p.Item, row.Item) && p.Problem != PrecheckProblem.None);
        }

        // With "Skip files too big for the Recycle Bin" on, those items are named in one note, not warned about one by
        // one. They stay ticked, so Step 2 still skips them and the Result page and the log say so (safety rule 2).
        var leftOut = CleanupPlanner.LeftOutUpFront(prechecks, Destination, _skipTooBig);
        if (leftOut.Count > 0)
        {
            Problems.Add(new CleanupProblemViewModel(CleanupWording.TooBigNote(leftOut.Count, leftOut.Sum(p => p.Size)), null));
        }

        foreach (var precheck in prechecks.Where(p => p.Problem is not (PrecheckProblem.None or PrecheckProblem.NotEnoughSpace)
            && !leftOut.Any(l => ReferenceEquals(l, p))))
        {
            var row = Items.First(r => ReferenceEquals(r.Item, precheck.Item));
            Problems.Add(new CleanupProblemViewModel(CleanupWording.Problem(precheck), row));
        }

        // Not enough room keeps Continue disabled until you untick items or pick another folder.
        var tooBig = prechecks.Where(p => p.Problem == PrecheckProblem.NotEnoughSpace).ToList();
        if (tooBig.Count > 0 && plan.Folder is { } folder)
        {
            Problems.Add(new CleanupProblemViewModel(CleanupWording.NotEnoughSpace(folder, CleanupPlanner.SpaceNeeded(prechecks)), null));
        }

        var folderProblem = CleanupPlanner.CheckFolder(plan);
        if (folderProblem is not null && ticked.Count > 0)
        {
            Problems.Add(new CleanupProblemViewModel(folderProblem, null));
        }

        OnPropertyChanged(nameof(HasProblems));
        CanContinue = CleanupPlanner.ToAct(ticked, prechecks).Count > 0 && tooBig.Count == 0 && folderProblem is null;
    }
}
