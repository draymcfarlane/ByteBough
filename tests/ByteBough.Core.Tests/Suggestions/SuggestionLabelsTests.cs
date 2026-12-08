using ByteBough.Core.Labels;
using ByteBough.Core.Suggestions;
using static ByteBough.Core.Tests.Suggestions.SuggestionsTestDrive;

namespace ByteBough.Core.Tests.Suggestions;

public class SuggestionLabelsTests
{
    private const string Kept = @"Users\you\Pictures\2026\IMG_2041.jpg";
    private const string Copy = @"Users\you\Desktop\IMG_2041 (1).jpg";
    private const string Older = @"Users\you\Documents\report_v12.docx";
    private const string Newest = @"Users\you\Documents\report_v13.docx";
    private const string Installer = @"Users\you\Downloads\SteamSetup.exe";
    private const string OldZip = @"Users\you\Downloads\old.zip";

    private readonly SuggestionsTestDrive _c = new();

    public SuggestionLabelsTests()
    {
        _c.Add(Kept, 3 * MB);
        _c.Add(Copy, 3 * MB);
        _c.Add(Older, MB, daysOld: 9);
        _c.Add(Newest, MB, daysOld: 8);
        _c.Add(Installer, 3 * MB);
        _c.Add(OldZip, 5 * MB, daysOld: 500);
    }

    [Fact]
    public async Task Suggested_files_get_the_matching_label_and_reason()
    {
        await _c.ScanAsync();

        SuggestionLabels.Apply(_c.Build(duplicates: [_c.Duplicate(Kept, Copy)]));

        AssertLabel(Copy, LabelKind.Duplicate, "Duplicate", @"Same contents as Pictures\2026\IMG_2041.jpg, which is kept.");
        AssertLabel(Older, LabelKind.LikelyVersion, "Likely version", "Looks like an older version of report_v13.docx.");
        AssertLabel(Installer, LabelKind.OldDownload, "Old download", "Installer for Steam, which is already installed.");
        AssertLabel(OldZip, LabelKind.OldDownload, "Old download", "In Downloads and not opened since before Dec 2025.");
    }

    [Fact]
    public async Task Old_download_reason_says_changed_when_last_opened_isnt_tracked()
    {
        await _c.ScanAsync();

        SuggestionLabels.Apply(_c.Build(lastAccessTracked: false));

        AssertLabel(OldZip, LabelKind.OldDownload, "Old download", "In Downloads and not changed since before Dec 2025.");
    }

    [Fact]
    public async Task Kept_copy_and_newest_version_stay_your_files()
    {
        await _c.ScanAsync();
        var keptBefore = _c.Node(Kept).Label;

        SuggestionLabels.Apply(_c.Build(duplicates: [_c.Duplicate(Kept, Copy)]));

        Assert.Same(keptBefore, _c.Node(Kept).Label);
        Assert.Equal(LabelKind.YourFiles, _c.Node(Newest).Label.Kind);
    }

    [Fact]
    public async Task Applying_a_newer_result_restores_files_no_longer_suggested()
    {
        await _c.ScanAsync();
        var copyBefore = _c.Node(Copy).Label;
        SuggestionLabels.Apply(_c.Build(duplicates: [_c.Duplicate(Kept, Copy)]));

        SuggestionLabels.Apply(_c.Build(duplicates: []));

        Assert.Same(copyBefore, _c.Node(Copy).Label);
        Assert.Equal(LabelKind.LikelyVersion, _c.Node(Older).Label.Kind);
    }

    [Fact]
    public async Task Only_your_files_are_relabeled()
    {
        _c.Add(@"Users\you\AppData\Local\Tool\cache_v1.bin", MB, daysOld: 9);
        _c.Add(@"Users\you\AppData\Local\Tool\cache_v2.bin", MB, daysOld: 8);
        await _c.ScanAsync();
        var appData = _c.Node(@"Users\you\AppData\Local\Tool\cache_v1.bin");
        var before = appData.Label;

        SuggestionLabels.Apply(_c.Build(duplicates: [_c.Duplicate(@"Users\you\AppData\Local\Tool\cache_v2.bin", @"Users\you\AppData\Local\Tool\cache_v1.bin")]));

        Assert.Same(before, appData.Label);
    }

    private void AssertLabel(string path, LabelKind kind, string chip, string reason)
    {
        var label = _c.Node(path).Label;
        Assert.Equal(kind, label.Kind);
        Assert.Equal(chip, label.Chip);
        Assert.Equal(reason, label.Reason);
        Assert.True(label.Selectable);
    }
}
