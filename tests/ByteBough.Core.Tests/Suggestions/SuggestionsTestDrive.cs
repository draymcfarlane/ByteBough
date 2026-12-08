using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Core.Suggestions;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Suggestions;

/// <summary>A fake C: drive for "you", labeled by the real rules, ready to build suggestions from.</summary>
internal sealed class SuggestionsTestDrive
{
    public const long MB = 1_048_576;

    /// <summary>A year before this is Nov 20, 2025, which the wording rounds up to "Dec 2025".</summary>
    public static readonly DateTime Now = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

    public static readonly InstalledApp[] Apps =
    [
        new("Steam", "Valve Corporation", @"C:\Program Files (x86)\Steam"),
        new("VLC media player", "VideoLAN", @"C:\Program Files\VideoLAN\VLC"),
    ];

    private readonly FakeDrive _drive = new();

    public ScanNode? Root { get; private set; }

    public void Add(string path, long size, int daysOld = 3) =>
        _drive.File(path, size, lastWriteUtc: Now.AddDays(-daysOld));

    public void Add(string path, long size, DateTime lastWriteUtc) =>
        _drive.File(path, size, lastWriteUtc: lastWriteUtc);

    public async Task<ScanNode> ScanAsync(IReadOnlyList<string>? mineFolders = null) =>
        Root = await TestScan.RootOf(_drive, new LabelEngine(RuleSet.LoadBuiltIn(), TestFolders.You, Apps, mineFolders));

    public SuggestionsResult Build(bool lastAccessTracked = true, IReadOnlyList<DuplicateGroup>? duplicates = null) =>
        SuggestionsBuilder.Build(Root!, new SuggestionInputs(TestFolders.You, Apps, Now, lastAccessTracked, duplicates));

    public ScanNode Node(string path) => TestScan.Find(Root!, path);

    public DuplicateGroup Duplicate(string keep, params string[] remove)
    {
        var kept = Node(keep);
        return new DuplicateGroup(kept.SizeOnDisk, kept, remove.Select(Node).ToList());
    }
}
