using System.Collections.ObjectModel;
using System.Globalization;
using ByteBough.App.Services;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Drives;
using ByteBough.Core.Explorer;
using ByteBough.Core.Formatting;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.ViewModels;

/// <summary>One step of the breadcrumb. The BreadcrumbBar shows <see cref="ToString"/>.</summary>
public sealed record Crumb(string Name, ScanNode Node)
{
    public override string ToString() => Name;
}

/// <summary>
/// Explorer: the scan as a tree with label chips, and the ticked items. Clean up… opens the two-step clean-up
/// dialog (CleanupFlow); nothing here changes a file itself.
/// </summary>
public sealed partial class ExplorerViewModel(
    AppState appState,
    NavigationService navigation,
    IDriveProvider driveProvider,
    CleanupFlow cleanupFlow,
    CleanupService cleanups)
    : ObservableObject
{
    private static readonly TimeSpan LiveRefreshInterval = TimeSpan.FromSeconds(1);

    private readonly Selection _selection = new();
    private ScanSession? _session;
    private TreeRows? _tree;
    private DispatcherQueueTimer? _timer;
    private bool _isShowing;
    private ScanNode? _focus;   // the folder the donut and breadcrumb show
    private ScanNode? _chosen;  // the item the details card shows

    /// <summary>Asks the page to select and scroll to a row (after a slice or breadcrumb click).</summary>
    public event Action<TreeRowViewModel>? RevealRequested;

    public PieViewModel Pie { get; } = new();

    public DetailsViewModel Details { get; } = new();

    /// <summary>The breadcrumb: the scan root down to the focused folder.</summary>
    public ObservableCollection<Crumb> Crumbs { get; } = [];

    /// <summary>The visible rows. A ListView shows them and only draws the ones on screen.</summary>
    public ObservableCollection<TreeRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoSession))]
    public partial bool HasSession { get; set; }

    public bool HasNoSession => !HasSession;

    [ObservableProperty]
    public partial string RootPath { get; set; } = "";

    [ObservableProperty]
    public partial string SelectionCountText { get; set; } = "No items selected";

    [ObservableProperty]
    public partial string SelectionDetailText { get; set; } = " · System items can't be selected";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearSelectionCommand), nameof(CleanUpCommand))]
    public partial bool HasSelection { get; set; }

    [ObservableProperty]
    public partial bool HasNote { get; set; }

    [ObservableProperty]
    public partial string NoteText { get; set; } = "";

    [ObservableProperty]
    public partial InfoBarSeverity NoteSeverity { get; set; } = InfoBarSeverity.Informational;

    /// <summary>Called when the screen opens.</summary>
    public void Show()
    {
        _isShowing = true;
        appState.LabelsChanged += OnLabelsChanged;
        _session = appState.CurrentSession;
        HasSession = _session is not null;
        if (_session is null)
        {
            return;
        }

        RootPath = _session.Root.FullPath;
        BuildRows(expanded: new HashSet<ScanNode>());
        Choose(_session.Root);

        if (_session.Completion.IsCompleted)
        {
            UpdateNote();
            return;
        }

        UpdateNote();
        _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Interval = LiveRefreshInterval;
        _timer.Tick += (_, _) => RefreshSizes();
        _timer.Start();
        _ = RebuildWhenDoneAsync(_session);
    }

    /// <summary>Called when the screen closes.</summary>
    public void Hide()
    {
        _isShowing = false;
        appState.LabelsChanged -= OnLabelsChanged;
        _timer?.Stop();
    }

    /// <summary>Expands or collapses a folder row.</summary>
    public void Toggle(TreeRowViewModel row)
    {
        if (_tree is null)
        {
            return;
        }

        int index = Rows.IndexOf(row);
        if (index < 0)
        {
            return;
        }

        var change = _tree.Toggle(index);
        row.Update(_tree.Rows[index]);
        Apply(change);
    }

    /// <summary>The user picked a row in the tree: show it in the details card and the donut.</summary>
    public void Select(TreeRowViewModel? row)
    {
        if (row?.Node is { } node)
        {
            Choose(node);
        }
    }

    /// <summary>A donut slice was clicked: open that folder (or pick that file) in the tree.</summary>
    public void OpenSlice(LiveChartsCore.ISeries? series)
    {
        if (Pie.SliceFor(series)?.Node is { } node)
        {
            Open(node);
        }
    }

    /// <summary>A breadcrumb was clicked.</summary>
    public void OpenCrumb(int index)
    {
        if (index >= 0 && index < Crumbs.Count)
        {
            Open(Crumbs[index].Node);
        }
    }

    /// <summary>Reveals <paramref name="node"/> in the tree and picks it.</summary>
    private void Open(ScanNode node)
    {
        if (_tree is null)
        {
            return;
        }

        Apply(_tree.Reveal(node));
        for (int i = 0; i < Rows.Count; i++)
        {
            if (!ReferenceEquals(Rows[i].Row, _tree.Rows[i]))
            {
                Rows[i].Update(_tree.Rows[i]); // folders Reveal opened now show an open arrow
            }
        }

        int index = _tree.IndexOf(node);
        if (index >= 0)
        {
            RevealRequested?.Invoke(Rows[index]); // the page selects it, which calls Select
        }
        else
        {
            Choose(node); // hidden behind a "+ N smaller items" row
        }
    }

    /// <summary>
    /// Shows <paramref name="node"/> in the details card. The donut and breadcrumb show the node itself when it's
    /// a folder with something in it, so clicking a slice drills in; otherwise the folder it's in.
    /// </summary>
    private void Choose(ScanNode node)
    {
        _chosen = node;
        Details.Show(node);
        var focus = node.IsFolder && node.Children.Count > 0 ? node : node.Parent ?? node;
        if (!ReferenceEquals(focus, _focus))
        {
            _focus = focus;
            Crumbs.Clear();
            var chain = new List<ScanNode>();
            for (var n = focus; n is not null; n = n.Parent)
            {
                chain.Add(n);
            }

            chain.Reverse();
            foreach (var n in chain)
            {
                Crumbs.Add(new Crumb(n.Parent is null ? n.FullPath : n.Name, n));
            }
        }

        Pie.Show(focus, _session!.Root);
    }

    [RelayCommand]
    private async Task RescanAsync()
    {
        if (_session is null)
        {
            return;
        }

        var path = _session.Root.FullPath;
        IReadOnlyList<DriveSummary> drives;
        try
        {
            drives = await Task.Run(driveProvider.GetDrives);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            drives = [];
        }

        var drive = drives.FirstOrDefault(d => WinPath.IsSameOrUnder(path, d.Root));
        appState.PendingScan = new ScanTarget(path, drive);
        navigation.Navigate(PageKeys.Scanning);
    }

    /// <summary>The user ticked or unticked a row's checkbox.</summary>
    public void SetChecked(TreeRowViewModel row, bool isChecked)
    {
        if (row.Node is not { } node)
        {
            return;
        }

        if (isChecked)
        {
            _selection.TryAdd(node); // refused for System items; the refresh below unticks the box again
        }
        else
        {
            _selection.Remove(node);
        }

        RefreshSelection();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ClearSelection()
    {
        _selection.Clear();
        RefreshSelection();
    }

    /// <summary>Clean up…: the ticked items, largest first, into the review dialog.</summary>
    [RelayCommand(CanExecute = nameof(CanCleanUp))]
    private async Task CleanUpAsync()
    {
        if (_session is not null)
        {
            await cleanupFlow.StartAsync(_session, CleanupPlanner.FromSelection(_selection));
        }
    }

    // Only once the scan read everything: while it runs, or after it was cancelled or failed, folders it
    // hadn't read yet look empty and selectable even when they hold System items, and sizes are too small.
    private bool CanCleanUp() => HasSelection && _session is { IsFullyScanned: true } && !cleanups.IsRunning;

    [RelayCommand]
    private void GoHome() => navigation.Navigate(PageKeys.Home);

    [RelayCommand]
    private void SeeSuggestions() => navigation.Navigate(PageKeys.Suggestions);

    /// <summary>Suggestions relabeled some files ("Duplicate", "Old download"): redraw the chips on screen.</summary>
    private void OnLabelsChanged(ScanSession session)
    {
        if (!_isShowing || session != _session)
        {
            return;
        }

        foreach (var row in Rows)
        {
            row.RefreshLabel();
        }

        if (_chosen is not null)
        {
            Details.Show(_chosen);
        }
    }

    private async Task RebuildWhenDoneAsync(ScanSession session)
    {
        try
        {
            await session.Completion;
        }
        catch (Exception)
        {
            // Shown in the note below.
        }

        _timer?.Stop();
        if (!_isShowing || session != _session)
        {
            return;
        }

        // Re-sort with the final sizes, keeping the folders the user opened.
        var expanded = new HashSet<ScanNode>(
            Rows.Where(r => r.Row.IsExpanded && r.Node is not null).Select(r => r.Node!), ReferenceEqualityComparer.Instance);
        BuildRows(expanded);
        RefreshChosen();
        UpdateNote();
        CleanUpCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Re-reads the donut and details card, whose sizes grow while a scan runs.</summary>
    private void RefreshChosen()
    {
        if (_chosen is not null && _focus is not null)
        {
            Details.Show(_chosen);
            Pie.Show(_focus, _session!.Root);
        }
    }

    private void BuildRows(HashSet<ScanNode> expanded)
    {
        var tree = new TreeRows(_session!.Root);
        for (int i = 1; i < tree.Rows.Count; i++)
        {
            if (tree.Rows[i].Node is { } node && expanded.Contains(node) && !tree.Rows[i].IsExpanded)
            {
                tree.Toggle(i);
            }
        }

        _tree = tree;
        _selection.RemoveUnselectable();
        Rows.Clear();
        for (int i = 0; i < tree.Rows.Count; i++)
        {
            Rows.Add(new TreeRowViewModel(tree.Rows[i], isRoot: i == 0, this));
        }

        RefreshSelection();
    }

    private void Apply(RowChange change)
    {
        for (int i = 0; i < change.Removed; i++)
        {
            Rows.RemoveAt(change.Index);
        }

        for (int i = 0; i < change.Inserted; i++)
        {
            var row = new TreeRowViewModel(_tree!.Rows[change.Index + i], isRoot: false, this);
            row.RefreshSelection(_selection);
            Rows.Insert(change.Index + i, row);
        }
    }

    private void RefreshSizes()
    {
        foreach (var row in Rows)
        {
            row.Refresh();
        }

        RefreshChosen();

        // Safety rule 3: something found since the last tick can make a ticked folder unselectable.
        if (_selection.RemoveUnselectable() > 0)
        {
            RefreshSelection();
        }
        else
        {
            RefreshSelectionText();
        }
    }

    private void RefreshSelection()
    {
        foreach (var row in Rows)
        {
            row.RefreshSelection(_selection);
        }

        RefreshSelectionText();
    }

    private void RefreshSelectionText()
    {
        int count = _selection.Count;
        HasSelection = count > 0;
        SelectionCountText = count switch
        {
            0 => "No items selected",
            1 => "1 item selected",
            _ => string.Create(CultureInfo.InvariantCulture, $"{count} items selected"),
        };
        SelectionDetailText = count > 0
            ? $" · {ByteSize.Format(_selection.TotalSize)} · System items can't be selected"
            : " · System items can't be selected";
    }

    private void UpdateNote()
    {
        var completion = _session!.Completion;
        (HasNote, NoteText, NoteSeverity) = completion switch
        {
            { IsCompleted: false } => (true, "Still scanning. Sizes update every second.", InfoBarSeverity.Informational),
            { IsFaulted: true } => (true, "The scan stopped because of an error, so sizes are incomplete. Rescan to clean up.", InfoBarSeverity.Error),
            { IsCanceled: true } or { Result: ScanOutcome.Cancelled } =>
                (true, "Scan cancelled, sizes are incomplete. Rescan to clean up.", InfoBarSeverity.Warning),
            _ when _session.MethodNote is { } note => (true, note, InfoBarSeverity.Informational), // why it wasn't a fast scan
            _ => (false, "", InfoBarSeverity.Informational),
        };
    }
}
