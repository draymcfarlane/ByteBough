using ByteBough.Core.Suggestions;

namespace ByteBough.App.Services;

public enum DuplicateSearchState
{
    NotStarted,
    Running,
    Stopped,
    Finished,
}

/// <summary>
/// The suggestions for one scan, kept while the app runs so leaving and reopening Suggestions doesn't
/// search for duplicates again or lose the ticks (call 8). Read and changed on the UI thread only.
/// </summary>
public sealed class ScanSuggestions
{
    /// <summary>The groups to show; null until the first build finishes.</summary>
    public SuggestionsResult? Result { get; internal set; }

    /// <summary>The duplicate search's answer, once it has finished.</summary>
    public IReadOnlyList<DuplicateGroup>? Duplicates { get; internal set; }

    public DuplicateSearchState DuplicateSearch { get; internal set; }

    public DuplicateProgress DuplicateProgress { get; internal set; }

    /// <summary>The ticked rows, by <see cref="KeyOf"/>, so ticks survive a rebuild and a trip to another page.</summary>
    public HashSet<string> TickedKeys { get; } = new(StringComparer.Ordinal);

    internal CancellationTokenSource? DuplicateCancel { get; set; }

    /// <summary>Something above changed: a new result, or the duplicate search moved on.</summary>
    public event Action? Changed;

    public static string KeyOf(SuggestionKind kind, SuggestionItem item) => $"{kind}\n{item.Title}\n{item.Detail}";

    internal void RaiseChanged() => Changed?.Invoke();
}
