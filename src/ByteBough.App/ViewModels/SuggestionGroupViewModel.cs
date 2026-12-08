using ByteBough.App.Services;
using ByteBough.Core.Formatting;
using ByteBough.Core.Labels;
using ByteBough.Core.Suggestions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>One card on Suggestions: a group's chip, description and size, a checkbox for the whole group, and its rows.</summary>
public sealed partial class SuggestionGroupViewModel : ObservableObject
{
    private readonly SuggestionsViewModel _owner;
    private bool _isUpdatingCheck;

    public SuggestionGroupViewModel(SuggestionKind kind, string chip, string description, SuggestionsViewModel owner)
    {
        Kind = kind;
        Chip = chip;
        Description = description;
        _owner = owner;
    }

    public SuggestionKind Kind { get; }

    public string Chip { get; }

    public string Description { get; }

    /// <summary>The chip colors: the same as the Explorer labels these suggestions give.</summary>
    public LabelKind ChipKind => Kind switch
    {
        SuggestionKind.SafeCaches => LabelKind.Cache,
        SuggestionKind.Duplicates => LabelKind.Duplicate,
        SuggestionKind.LikelyVersions => LabelKind.LikelyVersion,
        SuggestionKind.OldDownloads => LabelKind.OldDownload,
        _ => LabelKind.YourFiles,
    };

    public List<SuggestionItemViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial string SizeText { get; set; } = "";

    /// <summary>Ticked when every row is, empty when none is, and the in-between dash otherwise.</summary>
    [ObservableProperty]
    public partial bool? IsChecked { get; set; } = false;

    [ObservableProperty]
    public partial bool CanCheck { get; set; } = true;

    /// <summary>The duplicate search's line ("Looking for duplicates… 4.1 GB of 12 GB", or "Stopped").</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; } = "";

    public bool HasStatus => StatusText.Length > 0;

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    public partial bool IsStopped { get; set; }

    [ObservableProperty]
    public partial double SearchPercent { get; set; }

    /// <summary>Re-reads the rows' ticks after one of them changed.</summary>
    public void RefreshCheck()
    {
        var ticked = Items.Count(i => i.IsChecked);
        _isUpdatingCheck = true;
        IsChecked = ticked == 0 ? false : ticked == Items.Count ? true : null;
        _isUpdatingCheck = false;
    }

    partial void OnIsCheckedChanged(bool? value)
    {
        if (_isUpdatingCheck)
        {
            return;
        }

        // A click on the group's checkbox ticks or unticks every row (a dash becomes a tick).
        _owner.SetGroupChecked(this, value != false);
    }

    [RelayCommand]
    private void CancelSearch() => _owner.StopDuplicateSearch();

    [RelayCommand]
    private void LookAgain() => _owner.StartDuplicateSearch();
}

/// <summary>One row in a card: a checkbox, the title, a line of detail, and the size.</summary>
public sealed partial class SuggestionItemViewModel(SuggestionKind kind, SuggestionItem item, SuggestionsViewModel owner)
    : ObservableObject
{
    private bool _isUpdatingCheck;

    public SuggestionItem Item { get; } = item;

    public string Key { get; } = ScanSuggestions.KeyOf(kind, item);

    public string Title => Item.Title;

    public string Detail => Item.Detail;

    public string SizeText => ByteSize.Format(Item.Size);

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    /// <summary>Sets the tick without telling the page (used while building or for a whole group).</summary>
    public void SetChecked(bool value)
    {
        _isUpdatingCheck = true;
        IsChecked = value;
        _isUpdatingCheck = false;
    }

    partial void OnIsCheckedChanged(bool value)
    {
        if (!_isUpdatingCheck)
        {
            owner.SetItemChecked(this, value);
        }
    }
}
