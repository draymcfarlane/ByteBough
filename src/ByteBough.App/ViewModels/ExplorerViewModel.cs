using System.Collections.ObjectModel;
using System.Globalization;
using ByteBough.App.Services;
using ByteBough.Core.Explorer;
using ByteBough.Core.Formatting;
using ByteBough.Core.Scanning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.ViewModels;

/// <summary>
/// Explorer: the scan as a tree with label chips, and the items ticked for a future clean-up.
/// Nothing here changes any file; Clean up… stays disabled in Phase 1.
/// </summary>
public sealed partial class ExplorerViewModel(AppState appState, NavigationService navigation) : ObservableObject
{
    private static readonly TimeSpan LiveRefreshInterval = TimeSpan.FromSeconds(1);

    private readonly Selection _selection = new();
    private ScanSession? _session;
    private TreeRows? _tree;
    private DispatcherQueueTimer? _timer;
    private bool _isShowing;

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
    [NotifyCanExecuteChangedFor(nameof(ClearSelectionCommand))]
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
        _session = appState.CurrentSession;
        HasSession = _session is not null;
        if (_session is null)
        {
            return;
        }

        RootPath = _session.Root.FullPath;
        BuildRows(expanded: new HashSet<ScanNode>());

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

    [RelayCommand]
    private void GoHome() => navigation.Navigate(PageKeys.Home);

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
        UpdateNote();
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

        RefreshSelectionText();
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
            { IsFaulted: true } => (true, "The scan stopped because of an error, so sizes are incomplete.", InfoBarSeverity.Error),
            { IsCanceled: true } or { Result: ScanOutcome.Cancelled } =>
                (true, "Scan cancelled, sizes are incomplete.", InfoBarSeverity.Warning),
            _ => (false, "", InfoBarSeverity.Informational),
        };
    }
}
