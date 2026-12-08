using ByteBough.App.Services;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Formatting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>One path of an opened History row: where it was, its size, and why it didn't go if it didn't.</summary>
/// <param name="ResultText">"Skipped: in use" and the like; empty for a path that went.</param>
public sealed record HistoryPathViewModel(string Path, string SizeText, string ResultText, bool HasResult);

/// <summary>One clean-up on the History page. Details opens its paths, with Open and Export below them.</summary>
public sealed partial class HistoryRowViewModel : ObservableObject
{
    /// <summary>An opened row lists this many paths; the exported log has every one.</summary>
    public const int MaxPaths = 200;

    private readonly HistoryBatch _batch;
    private readonly Func<Task> _export;

    public HistoryRowViewModel(HistoryBatch batch, string when, Func<Task> export)
    {
        _batch = batch;
        _export = export;
        When = when;
    }

    public string Id => _batch.Id;

    public string When { get; }

    public string Title => _batch.Title;

    public string WentTo => _batch.WentTo;

    public string SizeText => ByteSize.Format(_batch.Size);

    public string OpenText => _batch.ToRecycleBin ? "Open Recycle Bin" : "Open folder";

    /// <summary>False for an old move whose folder wasn't logged and nothing moved.</summary>
    public bool CanOpen => _batch.ToRecycleBin || _batch.Folder is not null;

    /// <summary>The paths, read the first time the row opens.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<HistoryPathViewModel> Paths { get; private set; } = [];

    /// <summary>"…and 1,234 more. Export the log to see them all." when the row has more than <see cref="MaxPaths"/>.</summary>
    public string MoreText => $"…and {CountFormat.Full(_batch.Items.Count - MaxPaths)} more. Export the log to see them all.";

    public bool HasMore => _batch.Items.Count > MaxPaths;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleText))]
    public partial bool IsExpanded { get; set; }

    public string ToggleText => IsExpanded ? "Hide" : "Details";

    /// <summary>What a screen reader says for Details or Hide: "Details: npm cache".</summary>
    public string ToggleName => $"{ToggleText}: {Title}";

    partial void OnIsExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(ToggleName));
        if (value && Paths.Count == 0)
        {
            Paths = _batch.Items.Take(MaxPaths)
                .Select(i => new HistoryPathViewModel(i.Path, ByteSize.Format(i.Size), i.Went ? "" : i.ResultText, !i.Went))
                .ToList();
        }
    }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    /// <summary>Opens the Recycle Bin, or the folder the items went to, in File Explorer.</summary>
    [RelayCommand]
    private void Open()
    {
        if (CanOpen)
        {
            FileExplorer.Open(_batch.ToRecycleBin ? FileExplorer.RecycleBin : _batch.Folder!);
        }
    }

    [RelayCommand]
    private Task Export() => _export();
}
