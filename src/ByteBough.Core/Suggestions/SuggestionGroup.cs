using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>The groups on the Suggestions page, in the order they're shown.</summary>
public enum SuggestionKind
{
    SafeCaches,
    Duplicates,
    LikelyVersions,
    OldDownloads,
    LargestFiles,
}

/// <summary>One row on the Suggestions page: ticking it ticks all of <paramref name="Nodes"/>.</summary>
/// <param name="Size">The space the nodes take, counting each once.</param>
/// <param name="CopiesOf">For duplicates, the kept copy's name: clean-up lists the row as "2 copies of photo.jpg".</param>
public sealed record SuggestionItem(string Title, string Detail, IReadOnlyList<ScanNode> Nodes, long Size, string? CopiesOf = null)
{
    /// <summary>For duplicates, the copy being kept, checked again just before the others go.</summary>
    public ScanNode? Keep { get; init; }
}

/// <param name="Size">The space the group's items take, counting each node once.</param>
public sealed record SuggestionGroup(SuggestionKind Kind, string Chip, string Description, IReadOnlyList<SuggestionItem> Items, long Size);

/// <summary>Everything the Suggestions page shows for one scan.</summary>
/// <param name="CouldFree">"You could free up to": every group but Largest files, counting each node once.</param>
/// <param name="Labels">The Explorer label each suggested file of yours gets; <see cref="SuggestionLabels.Apply"/> puts them on.</param>
public sealed record SuggestionsResult(ScanNode Root, IReadOnlyList<SuggestionGroup> Groups, long CouldFree,
    IReadOnlyDictionary<ScanNode, Label> Labels)
{
    public string RootPath => Root.FullPath;
}

/// <summary>What the suggestions need besides the scan.</summary>
/// <param name="LastAccessTracked">Whether Windows keeps last-opened dates on the scanned drive.</param>
/// <param name="Duplicates">The duplicate search's answer, or null while it hasn't finished.</param>
public sealed record SuggestionInputs(KnownFolders Folders, IReadOnlyList<InstalledApp> Apps, DateTime NowUtc,
    bool LastAccessTracked, IReadOnlyList<DuplicateGroup>? Duplicates);
