using ByteBough.Core.Labels;
using ByteBough.Core.Suggestions;
using static ByteBough.Core.Tests.Suggestions.SuggestionsTestDrive;

namespace ByteBough.Core.Tests.Suggestions;

public class SuggestionsBuilderTests
{
    private readonly SuggestionsTestDrive _c = new();

    [Fact]
    public async Task Could_free_counts_each_node_once()
    {
        _c.Add(@"Users\you\AppData\Local\npm-cache\_cacache\index", 5 * MB);
        _c.Add(@"Users\you\Documents\disk.iso", 10 * MB);
        _c.Add(@"Users\you\Downloads\old-project\disk.iso", 10 * MB, daysOld: 600);
        _c.Add(@"Users\you\Downloads\old-project\notes.txt", MB, daysOld: 610);
        _c.Add(@"Users\you\Documents\report_v1.docx", MB, daysOld: 9);
        _c.Add(@"Users\you\Documents\report_v2.docx", MB, daysOld: 8);
        await _c.ScanAsync();

        var result = _c.Build(duplicates: [_c.Duplicate(@"Users\you\Documents\disk.iso", @"Users\you\Downloads\old-project\disk.iso")]);

        Assert.Equal(
            [SuggestionKind.SafeCaches, SuggestionKind.Duplicates, SuggestionKind.LikelyVersions, SuggestionKind.OldDownloads],
            result.Groups.Select(g => g.Kind));
        // The npm cache, the old version, and the old folder, which also holds the duplicate.
        Assert.Equal(17 * MB, result.CouldFree);
        Assert.Equal(@"C:\", result.RootPath);
    }

    [Fact]
    public async Task System_items_never_appear()
    {
        _c.Add(@"Windows\Temp\old.log", MB, daysOld: 30);
        _c.Add(@"Windows\Installer\huge.msi", 500 * MB, daysOld: 900);
        _c.Add(@"Windows\Web\photo.jpg", 2 * MB);
        _c.Add(@"Users\you\Documents\photo.jpg", 2 * MB);
        await _c.ScanAsync();

        var result = _c.Build(duplicates: [_c.Duplicate(@"Users\you\Documents\photo.jpg", @"Windows\Web\photo.jpg")]);

        Assert.Empty(result.Groups);
        Assert.Equal(0, result.CouldFree);
    }

    [Fact]
    public async Task Temp_items_newer_than_7_days_are_left_out()
    {
        _c.Add(@"Users\you\AppData\Local\Temp\old.tmp", MB, daysOld: 10);
        _c.Add(@"Users\you\AppData\Local\Temp\new.tmp", MB, daysOld: 2);
        _c.Add(@"Users\you\AppData\Local\Temp\old-folder\a.tmp", MB, daysOld: 30);
        _c.Add(@"Users\you\AppData\Local\Temp\busy-folder\a.tmp", MB, daysOld: 30);
        _c.Add(@"Users\you\AppData\Local\Temp\busy-folder\b.tmp", MB, daysOld: 1);
        await _c.ScanAsync();

        var group = Assert.Single(_c.Build().Groups);
        var item = Assert.Single(group.Items);

        Assert.Equal("Safe caches", group.Chip);
        Assert.Equal("Apps rebuild these when needed", group.Description);
        Assert.Equal("Windows temp files", item.Title);
        Assert.Equal(@"C:\Users\you\AppData\Local\Temp · older than 7 days", item.Detail);
        Assert.Equal(["old-folder", "old.tmp"], item.Nodes.Select(n => n.Name).Order(StringComparer.Ordinal));
        Assert.Equal(2 * MB, item.Size);
    }

    [Fact]
    public async Task Cache_items_use_the_rule_name_and_note()
    {
        _c.Add(@"Users\you\AppData\Local\npm-cache\_cacache\index", 6 * MB);
        _c.Add(@"Users\you\AppData\Local\Google\Chrome\User Data\Default\Cache\data_1", MB);
        _c.Add(@"Users\you\AppData\Local\Google\Chrome\User Data\Default\Code Cache\js\index", MB);
        _c.Add(@"Users\you\AppData\Local\Google\Chrome\User Data\Profile 1\Cache\data_1", MB);
        await _c.ScanAsync();

        var items = Assert.Single(_c.Build().Groups).Items;

        Assert.Collection(items,
            npm =>
            {
                Assert.Equal("npm cache", npm.Title);
                Assert.Equal(@"C:\Users\you\AppData\Local\npm-cache", npm.Detail);
            },
            chrome =>
            {
                Assert.Equal("Chrome cache", chrome.Title);
                Assert.Equal("Close Chrome first. Signed-in sites stay signed in", chrome.Detail);
                Assert.Equal(3, chrome.Nodes.Count);
                Assert.Equal(3 * MB, chrome.Size);
            });
    }

    [Fact]
    public async Task A_marked_cache_is_not_offered_on_Suggestions()
    {
        _c.Add(@"Users\you\AppData\Local\npm-cache\_cacache\index", 6 * MB);
        _c.Add(@"Users\you\AppData\Local\Google\Chrome\User Data\Default\Cache\data_1", MB);
        await _c.ScanAsync(mineFolders: [@"C:\Users\you\AppData\Local\npm-cache"]);

        var items = Assert.Single(_c.Build().Groups).Items;

        Assert.Equal("Chrome cache", Assert.Single(items).Title);
    }

    [Fact]
    public async Task Empty_groups_are_hidden()
    {
        _c.Add(@"Users\you\Documents\notes.txt", MB);
        await _c.ScanAsync();

        var searched = _c.Build(duplicates: []);
        var notSearchedYet = _c.Build(duplicates: null);

        Assert.Empty(searched.Groups);
        Assert.Equal(0, searched.CouldFree);
        Assert.Empty(notSearchedYet.Groups);
    }

    [Fact]
    public async Task Version_title_shows_first_and_last()
    {
        for (var v = 1; v <= 13; v++)
        {
            _c.Add($@"Users\you\Documents\report_v{v}.docx", MB, daysOld: 20 - v);
        }

        _c.Add(@"Users\you\Documents\Resume_final.pdf", MB, daysOld: 9);
        _c.Add(@"Users\you\Documents\Resume_final2.pdf", MB, daysOld: 8);
        _c.Add(@"Users\you\Documents\Resume_FINAL_real.pdf", MB, daysOld: 5);
        await _c.ScanAsync();

        var group = Assert.Single(_c.Build().Groups);

        Assert.Equal("Likely versions", group.Chip);
        Assert.Equal("Guessed from names and dates. Check before removing", group.Description);
        Assert.Collection(group.Items,
            report =>
            {
                Assert.Equal("report_v1.docx … report_v12.docx", report.Title);
                Assert.Equal("Keeping the newest: report_v13.docx (Nov 13)", report.Detail);
                Assert.Equal(12, report.Nodes.Count);
            },
            resume =>
            {
                Assert.Equal("Resume_final.pdf, Resume_final2.pdf", resume.Title);
                Assert.Equal("Keeping the newest: Resume_FINAL_real.pdf (Nov 15)", resume.Detail);
            });
    }

    [Fact]
    public async Task Duplicate_detail_names_the_kept_copy()
    {
        _c.Add(@"Users\you\Downloads\ubuntu-24.04.iso", 20 * MB);
        _c.Add(@"Users\you\Desktop\ubuntu-24.04 (1).iso", 20 * MB);
        _c.Add(@"Users\you\Pictures\2026\IMG_2041.jpg", 3 * MB);
        _c.Add(@"Users\you\Downloads\IMG_2041 (1).jpg", 3 * MB);
        _c.Add(@"Users\you\Downloads\IMG_2041 (2).jpg", 3 * MB);
        await _c.ScanAsync();

        var result = _c.Build(duplicates:
        [
            _c.Duplicate(@"Users\you\Pictures\2026\IMG_2041.jpg", @"Users\you\Downloads\IMG_2041 (1).jpg", @"Users\you\Downloads\IMG_2041 (2).jpg"),
            _c.Duplicate(@"Users\you\Downloads\ubuntu-24.04.iso", @"Users\you\Desktop\ubuntu-24.04 (1).iso"),
        ]);
        var group = result.Groups.Single(g => g.Kind == SuggestionKind.Duplicates);

        Assert.Equal("Duplicates", group.Chip);
        Assert.Equal("Exact copies, matched by file contents", group.Description);
        Assert.Collection(group.Items,
            ubuntu =>
            {
                Assert.Equal("ubuntu-24.04.iso (2 copies)", ubuntu.Title);
                Assert.Equal(@"Keeping Downloads\ubuntu-24.04.iso · removing Desktop\ubuntu-24.04 (1).iso", ubuntu.Detail);
                Assert.Equal(20 * MB, ubuntu.Size);
                Assert.Equal("ubuntu-24.04.iso", ubuntu.CopiesOf);
                Assert.EndsWith(@"\Downloads\ubuntu-24.04.iso", ubuntu.Keep?.FullPath);
            },
            photo =>
            {
                Assert.Equal("IMG_2041.jpg (3 copies)", photo.Title);
                Assert.Equal("IMG_2041.jpg", photo.CopiesOf);
                Assert.Equal(@"Keeping Pictures\2026 · removing 2 copies in Downloads", photo.Detail);
                Assert.Equal(6 * MB, photo.Size);
            });
    }

    [Fact]
    public async Task Old_downloads_wording_when_last_opened_isnt_tracked()
    {
        _c.Add(@"Users\you\Downloads\SteamSetup.exe", 3 * MB, daysOld: 20);
        _c.Add(@"Users\you\Downloads\vlc-3.0.21-win64.exe", 2 * MB, daysOld: 400);
        _c.Add(@"Users\you\Downloads\old.zip", 5 * MB, daysOld: 500);
        _c.Add(@"Users\you\Downloads\old.pdf", MB, daysOld: 400);
        _c.Add(@"Users\you\Downloads\recent.pdf", MB, daysOld: 30);
        await _c.ScanAsync();

        var group = Assert.Single(_c.Build(lastAccessTracked: false).Groups);

        Assert.Equal("Old downloads", group.Chip);
        Assert.Equal("In Downloads and not changed in over a year", group.Description);
        Assert.Collection(group.Items,
            installers =>
            {
                Assert.Equal("2 installers for apps you already have", installers.Title);
                Assert.Equal("e.g. SteamSetup.exe, vlc-3.0.21-win64.exe", installers.Detail);
                Assert.Equal(5 * MB, installers.Size);
            },
            other =>
            {
                Assert.Equal("2 other files", other.Title);
                Assert.Equal("Last changed before Dec 2025 · review in Explorer", other.Detail);
                Assert.Equal(6 * MB, other.Size);
            });
    }

    [Fact]
    public async Task Old_downloads_wording_when_last_opened_is_tracked()
    {
        _c.Add(@"Users\you\Downloads\old.zip", 5 * MB, daysOld: 500);
        await _c.ScanAsync();

        var group = Assert.Single(_c.Build(lastAccessTracked: true).Groups);
        var item = Assert.Single(group.Items);

        Assert.Equal("In Downloads and not opened in over a year", group.Description);
        Assert.Equal("1 file", item.Title);
        Assert.Equal("Last opened before Dec 2025 · review in Explorer", item.Detail);
    }

    [Fact]
    public async Task Largest_files_skips_files_already_suggested()
    {
        _c.Add(@"Users\you\Videos\holiday.mkv", 300 * MB);
        _c.Add(@"Users\you\Downloads\old-backup.zip", 200 * MB, daysOld: 500);
        _c.Add(@"Users\you\Downloads\old-project\disk.img", 150 * MB, daysOld: 500);
        _c.Add(@"Users\you\Documents\thesis.pdf", 50 * MB);
        _c.Add(@"Program Files\Game\data.pak", 400 * MB);
        await _c.ScanAsync();

        var result = _c.Build();
        var largest = result.Groups.Single(g => g.Kind == SuggestionKind.LargestFiles);
        var item = Assert.Single(largest.Items);

        Assert.Equal("Largest files", largest.Chip);
        Assert.Equal("Your biggest files. Only you know if you still need them", largest.Description);
        Assert.Equal("holiday.mkv", item.Title);
        Assert.Equal(@"C:\Users\you\Videos", item.Detail);
        Assert.Equal(350 * MB, result.CouldFree); // Largest files isn't counted
    }

    [Fact]
    public async Task Largest_files_lists_at_most_20()
    {
        for (var i = 1; i <= 25; i++)
        {
            _c.Add($@"Users\you\Videos\clip{i:00}.mp4", (100 + i) * MB);
        }

        await _c.ScanAsync();

        var items = Assert.Single(_c.Build().Groups).Items;

        Assert.Equal(20, items.Count);
        Assert.Equal("clip25.mp4", items[0].Title);
        Assert.Equal("clip06.mp4", items[^1].Title);
    }

    [Fact]
    public async Task Suggestion_labels_are_still_your_files_to_the_finders()
    {
        _c.Add(@"Users\you\Documents\report_v1.docx", MB, daysOld: 9);
        _c.Add(@"Users\you\Documents\report_v2.docx", MB, daysOld: 8);
        _c.Add(@"Users\you\Downloads\old.zip", 5 * MB, daysOld: 500);
        _c.Add(@"Users\you\Videos\holiday.mkv", 300 * MB);
        await _c.ScanAsync();

        var first = _c.Build();
        SuggestionLabels.Apply(first);
        var again = _c.Build();

        Assert.Equal(first.Groups.Select(g => g.Kind), again.Groups.Select(g => g.Kind));
        Assert.Equal(first.CouldFree, again.CouldFree);
        Assert.Equal(LabelKind.LikelyVersion, _c.Node(@"Users\you\Documents\report_v1.docx").Label.Kind);
    }

    // Ticking both rows would otherwise remove every copy, though the Duplicates row says one is kept.
    [Fact]
    public async Task A_kept_duplicate_is_not_offered_as_an_older_version()
    {
        _c.Add(@"Users\you\Documents\resume.pdf", MB, daysOld: 30);
        _c.Add(@"Users\you\Documents\resume (1).pdf", MB, daysOld: 3);
        _c.Add(@"Users\you\Documents\cv.pdf", MB, daysOld: 40);
        await _c.ScanAsync();

        var result = _c.Build(duplicates: [_c.Duplicate(@"Users\you\Documents\resume.pdf", @"Users\you\Documents\cv.pdf")]);

        var kept = _c.Node(@"Users\you\Documents\resume.pdf");
        Assert.Equal([SuggestionKind.Duplicates], result.Groups.Select(g => g.Kind));
        Assert.DoesNotContain(kept, result.Labels.Keys);
    }

    [Fact]
    public async Task An_old_download_that_is_or_holds_a_kept_duplicate_is_not_offered()
    {
        _c.Add(@"Users\you\Downloads\notes.zip", MB, daysOld: 600);
        _c.Add(@"Users\you\Desktop\notes.zip", MB);
        _c.Add(@"Users\you\Downloads\old-project\disk.iso", 10 * MB, daysOld: 600);
        _c.Add(@"Users\you\Documents\disk.iso", 10 * MB);
        _c.Add(@"Users\you\Downloads\other.pdf", MB, daysOld: 600);
        await _c.ScanAsync();

        var result = _c.Build(duplicates:
        [
            _c.Duplicate(@"Users\you\Downloads\notes.zip", @"Users\you\Desktop\notes.zip"),
            _c.Duplicate(@"Users\you\Downloads\old-project\disk.iso", @"Users\you\Documents\disk.iso"),
        ]);

        var old = Assert.Single(result.Groups, g => g.Kind == SuggestionKind.OldDownloads);
        var item = Assert.Single(old.Items);
        Assert.Equal("1 file", item.Title);
        Assert.Equal([_c.Node(@"Users\you\Downloads\other.pdf")], item.Nodes);
    }

    // Ticking both rows would otherwise remove what one row says it keeps.
    [Fact]
    public async Task What_a_group_keeps_is_not_offered_elsewhere()
    {
        // Every version is over a year old: the newest is kept, so it isn't an old download.
        _c.Add(@"Users\you\Downloads\budget_v1.xlsx", MB, daysOld: 500);
        _c.Add(@"Users\you\Downloads\budget_v2.xlsx", MB, daysOld: 450);
        // The newest version of a big video, and the copy a Duplicates row keeps, aren't offered as largest files.
        _c.Add(@"Users\you\Videos\talk_v1.mp4", 300 * MB, daysOld: 20);
        _c.Add(@"Users\you\Videos\talk_v2.mp4", 400 * MB, daysOld: 10);
        _c.Add(@"Users\you\Desktop\movie.mp4", 500 * MB, daysOld: 5);
        _c.Add(@"Users\you\Documents\movie-copy.mp4", 500 * MB, daysOld: 5);
        _c.Add(@"Users\you\Videos\film.mkv", 200 * MB);
        await _c.ScanAsync();

        var result = _c.Build(duplicates: [_c.Duplicate(@"Users\you\Desktop\movie.mp4", @"Users\you\Documents\movie-copy.mp4")]);

        var old = result.Groups.Single(g => g.Kind == SuggestionKind.OldDownloads);
        Assert.Equal([_c.Node(@"Users\you\Downloads\budget_v1.xlsx")], old.Items.SelectMany(i => i.Nodes));
        var largest = result.Groups.Single(g => g.Kind == SuggestionKind.LargestFiles);
        Assert.Equal(["film.mkv"], largest.Items.Select(i => i.Title));
    }
}
