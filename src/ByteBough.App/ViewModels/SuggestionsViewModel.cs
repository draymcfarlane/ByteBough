using System.Collections.ObjectModel;
using System.Globalization;
using ByteBough.App.Services;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Formatting;
using ByteBough.Core.Scanning;
using ByteBough.Core.Suggestions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>A filter chip above the cards: "All · 43 GB", then one per group.</summary>
public sealed partial class SuggestionFilterViewModel(string text, SuggestionKind? kind, SuggestionsViewModel owner) : ObservableObject
{
    public string Text { get; } = text;

    /// <summary>The group it shows, or null for All.</summary>
    public SuggestionKind? Kind { get; } = kind;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [RelayCommand]
    private void Choose() => owner.ChooseFilter(this);
}

/// <summary>
/// The Suggestions screen (design 4): the groups ByteBough found for the scan Explorer shows, with
/// checkboxes. Nothing is ticked until you tick it (call 6), and the ticks are separate from Explorer's (call 12).
/// The duplicate search starts when the page opens (call 8). Clean up… opens the two-step clean-up dialog.
/// </summary>
public sealed partial class SuggestionsViewModel(
    AppState appState,
    NavigationService navigation,
    SuggestionsService suggestions,
    CleanupFlow cleanupFlow,
    CleanupService cleanups)
    : ObservableObject
{
    public const string IntroText = "Nothing is selected until you tick it. System files never show up here.";

    private SuggestionTicks _ticks = new();
    private ScanSession? _session;
    private ScanSuggestions? _state;
    private SuggestionKind? _filter;
    private bool _isShowing;

    // What the cards show now, so a progress report only updates the Duplicates card's line.
    private SuggestionsResult? _shownResult;
    private DuplicateSearchState _shownSearch;
    private SuggestionGroupViewModel? _searchCard;

    // Every card; Groups holds only the ones the chosen filter shows. Hiding a card instead
    // would still leave the list's spacing around it, so the gap between cards would double.
    private List<SuggestionGroupViewModel> _allGroups = [];

    public ObservableCollection<SuggestionFilterViewModel> Filters { get; } = [];

    public ObservableCollection<SuggestionGroupViewModel> Groups { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoResult))]
    public partial bool HasResult { get; set; }

    public bool HasNoResult => !HasResult;

    [ObservableProperty]
    public partial string EmptyText { get; set; } = "";

    [ObservableProperty]
    public partial bool ShowGoHome { get; set; }

    [ObservableProperty]
    public partial string Heading { get; set; } = "Suggestions";

    [ObservableProperty]
    public partial string CouldFreeText { get; set; } = "";

    /// <summary>Shown when the scan found nothing worth suggesting.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial string SelectionCountText { get; set; } = "No items selected";

    [ObservableProperty]
    public partial string SelectionDetailText { get; set; } = "";

    /// <summary>Called when the screen opens.</summary>
    public void Show()
    {
        _isShowing = true;
        _session = appState.CurrentSession;
        if (_session is null)
        {
            ShowNothing("Scan a drive or folder first. Suggestions come from what the scan finds.", goHome: true);
            return;
        }

        if (!_session.Completion.IsCompleted)
        {
            ShowNothing("Suggestions appear when the scan finishes.", goHome: false);
            _ = ShowWhenScanEndsAsync(_session);
            return;
        }

        _state = appState.SuggestionsFor(_session);
        _state.Changed += OnStateChanged;
        Rebuild();

        if (_state.Result is null)
        {
            _ = suggestions.RefreshAsync(_session);
        }

        if (_state.DuplicateSearch == DuplicateSearchState.NotStarted)
        {
            StartDuplicateSearch();
        }
    }

    /// <summary>Called when the screen closes. A running duplicate search carries on.</summary>
    public void Hide()
    {
        _isShowing = false;
        if (_state is not null)
        {
            _state.Changed -= OnStateChanged;
        }
    }

    [RelayCommand]
    private void GoHome() => navigation.Navigate(PageKeys.Home);

    /// <summary>Clean up…: one item per ticked row, in the order they were ticked, into the review dialog.</summary>
    [RelayCommand(CanExecute = nameof(CanCleanUp))]
    private async Task CleanUpAsync()
    {
        if (_session is not null)
        {
            await cleanupFlow.StartAsync(_session, CleanupPlanner.FromTicks(_ticks));
        }
    }

    // Only on a scan that read everything (see ExplorerViewModel.CanCleanUp).
    private bool CanCleanUp() => _ticks.Count > 0 && _session is { IsFullyScanned: true } && !cleanups.IsRunning;

    public void ChooseFilter(SuggestionFilterViewModel chosen)
    {
        _filter = chosen.Kind;
        foreach (var filter in Filters)
        {
            filter.IsSelected = ReferenceEquals(filter, chosen);
        }

        Groups.Clear();
        foreach (var group in _allGroups.Where(g => _filter is null || g.Kind == _filter))
        {
            Groups.Add(group);
        }
    }

    public void StartDuplicateSearch()
    {
        if (_session is not null)
        {
            _ = suggestions.FindDuplicatesAsync(_session);
        }
    }

    public void StopDuplicateSearch()
    {
        if (_session is not null)
        {
            suggestions.StopDuplicateSearch(_session);
        }
    }

    public void SetGroupChecked(SuggestionGroupViewModel group, bool value)
    {
        foreach (var item in group.Items)
        {
            item.SetChecked(value);
            Remember(item);
        }

        group.RefreshCheck();
        RefreshSelection();
    }

    public void SetItemChecked(SuggestionItemViewModel item, bool value)
    {
        Remember(item);
        _allGroups.FirstOrDefault(g => g.Items.Contains(item))?.RefreshCheck();
        RefreshSelection();
    }

    private void Remember(SuggestionItemViewModel item)
    {
        if (item.IsChecked)
        {
            _state?.TickedKeys.Add(item.Key);
            _ticks.Tick(item.Item);
        }
        else
        {
            _state?.TickedKeys.Remove(item.Key);
            _ticks.Untick(item.Item);
        }
    }

    private void OnStateChanged()
    {
        if (!_isShowing || _state is null)
        {
            return;
        }

        if (_searchCard is not null && ReferenceEquals(_state.Result, _shownResult) && _state.DuplicateSearch == _shownSearch)
        {
            ShowSearch(_searchCard);
            return;
        }

        Rebuild();
    }

    private async Task ShowWhenScanEndsAsync(ScanSession session)
    {
        try
        {
            await session.Completion;
        }
        catch (Exception)
        {
            return; // the scan failed: nothing to suggest
        }

        if (_isShowing && session == appState.CurrentSession)
        {
            Hide();
            Show();
        }
    }

    private void ShowNothing(string text, bool goHome)
    {
        HasResult = false;
        EmptyText = text;
        ShowGoHome = goHome;
    }

    /// <summary>Lays out the cards from the latest result, keeping the ticks and the chosen filter.</summary>
    private void Rebuild()
    {
        if (_session is null || _state is null)
        {
            return;
        }

        Heading = $"Suggestions for {_session.Root.FullPath}";
        if (_state.Result is not { } result)
        {
            ShowNothing("Looking through the scan…", goHome: false);
            return;
        }

        _ticks = new SuggestionTicks();
        _searchCard = null;
        var groups = new List<SuggestionGroupViewModel>();
        foreach (var group in result.Groups)
        {
            var card = new SuggestionGroupViewModel(group.Kind, group.Chip, group.Description, this)
            {
                SizeText = ByteSize.Format(group.Size),
            };
            foreach (var item in group.Items)
            {
                var row = new SuggestionItemViewModel(group.Kind, item, this);
                row.SetChecked(_state.TickedKeys.Contains(row.Key));
                if (row.IsChecked)
                {
                    _ticks.Tick(item);
                }

                card.Items.Add(row);
            }

            card.RefreshCheck();
            groups.Add(card);
        }

        // While duplicates are being looked for, their card says so, second like in the design.
        if (_state.DuplicateSearch != DuplicateSearchState.Finished)
        {
            var searching = new SuggestionGroupViewModel(SuggestionKind.Duplicates, "Duplicates", "Exact copies, matched by file contents", this)
            {
                CanCheck = false,
            };
            ShowSearch(searching);
            _searchCard = searching;
            var index = groups.FindIndex(g => g.Kind > SuggestionKind.Duplicates);
            groups.Insert(index < 0 ? groups.Count : index, searching);
        }

        _allGroups = groups;
        Filters.Clear();
        Filters.Add(new SuggestionFilterViewModel($"All · {ByteSize.Format(result.CouldFree)}", null, this));
        foreach (var group in groups)
        {
            Filters.Add(new SuggestionFilterViewModel(group.Chip, group.Kind, this));
        }

        if (_filter is { } kind && groups.All(g => g.Kind != kind))
        {
            _filter = null;
        }

        ChooseFilter(Filters.First(f => f.Kind == _filter));

        _shownResult = result;
        _shownSearch = _state.DuplicateSearch;
        CouldFreeText = ByteSize.Format(result.CouldFree);
        IsEmpty = groups.Count == 0;
        HasResult = true;
        RefreshSelection();
    }

    private void ShowSearch(SuggestionGroupViewModel card)
    {
        var progress = _state!.DuplicateProgress;
        card.IsStopped = _state.DuplicateSearch == DuplicateSearchState.Stopped;
        card.IsSearching = !card.IsStopped;
        switch (_state.DuplicateSearch)
        {
            case DuplicateSearchState.Stopped:
                card.StatusText = "Stopped";
                break;
            default:
                card.StatusText = progress.BytesToHash > 0
                    ? $"Looking for duplicates… {ByteSize.Format(progress.BytesHashed)} of {ByteSize.Format(progress.BytesToHash)}"
                    : "Looking for duplicates…";
                card.SearchPercent = progress.BytesToHash > 0 ? 100.0 * progress.BytesHashed / progress.BytesToHash : 0;
                break;
        }
    }

    private void RefreshSelection()
    {
        var count = _ticks.Count;
        SelectionCountText = count switch
        {
            0 => "No items selected",
            1 => "1 item selected",
            _ => string.Create(CultureInfo.InvariantCulture, $"{CountFormat.Full(count)} items selected"),
        };
        SelectionDetailText = count > 0 ? $" · {ByteSize.Format(_ticks.TotalSize)}" : "";
        if (_session is { IsFullyScanned: false, Completion.IsCompleted: true })
        {
            SelectionDetailText += " · The scan didn't finish, so rescan to clean up";
        }

        CleanUpCommand.NotifyCanExecuteChanged();
    }
}
