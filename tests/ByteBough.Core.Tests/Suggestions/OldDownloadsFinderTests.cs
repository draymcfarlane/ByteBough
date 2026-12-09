using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Core.Suggestions;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Suggestions;

public class OldDownloadsFinderTests
{
    private const long MB = 1_048_576;
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly InstalledApp[] Apps =
    [
        new("Steam", "Valve Corporation", @"C:\Program Files (x86)\Steam"),
        new("VLC media player", "VideoLAN", @"C:\Program Files\VideoLAN\VLC"),
        new("Python 3.12.4 (64-bit)", "Python Software Foundation", null),
        new("7-Zip 24.08 (x64)", "Igor Pavlov", @"C:\Program Files\7-Zip"),
    ];

    private readonly FakeDrive _drive = new();

    [Fact]
    public void SteamSetup_matches_Steam()
    {
        Assert.Equal("Steam", OldDownloadsFinder.InstalledAppFor("SteamSetup.exe", Apps));
    }

    [Fact]
    public void Vlc_installer_matches_VLC_media_player()
    {
        Assert.Equal("VLC media player", OldDownloadsFinder.InstalledAppFor("vlc-3.0.21-win64.exe", Apps));
    }

    [Theory]
    [InlineData("python-3.12.4-amd64.exe", "Python 3.12.4 (64-bit)")]
    [InlineData("steam_installer_x64.msi", "Steam")]
    [InlineData("Steam Web Setup.MSI", "Steam")]
    [InlineData("STEAM.appx", "Steam")]
    public void Other_installer_names_match(string fileName, string expected)
    {
        Assert.Equal(expected, OldDownloadsFinder.InstalledAppFor(fileName, Apps));
    }

    [Theory]
    [InlineData("DiscordSetup.exe")] // not installed
    [InlineData("Steam.zip")] // not an installer
    [InlineData("setup_x64.exe")] // nothing left
    [InlineData("7z2408-x64.exe")] // nothing before the version
    [InlineData("SteamDeckTools.exe")] // not the same first word
    public void Unknown_installer_is_not_matched(string fileName)
    {
        Assert.Null(OldDownloadsFinder.InstalledAppFor(fileName, Apps));
    }

    [Fact]
    public async Task Installer_counts_even_when_recent()
    {
        _drive.File(@"Users\you\Downloads\SteamSetup.exe", 2 * MB, lastWriteUtc: Now.AddDays(-2));
        _drive.File(@"Users\you\Downloads\DiscordSetup.exe", 2 * MB, lastWriteUtc: Now.AddDays(-2));

        var result = await FindAsync(lastAccessTracked: true);

        Assert.Equal(["SteamSetup.exe"], result.Installers.Select(n => n.Name));
        Assert.Empty(result.OtherOld);
    }

    [Fact]
    public async Task Old_installers_are_only_listed_as_installers()
    {
        _drive.File(@"Users\you\Downloads\SteamSetup.exe", 2 * MB, lastWriteUtc: Now.AddMonths(-30));

        var result = await FindAsync(lastAccessTracked: false);

        Assert.Single(result.Installers);
        Assert.Empty(result.OtherOld);
    }

    [Fact]
    public async Task Opened_11_months_ago_is_not_old()
    {
        _drive.File(@"Users\you\Downloads\notes.pdf", MB, lastWriteUtc: Now.AddMonths(-20), lastAccessUtc: Now.AddMonths(-11));

        var result = await FindAsync(lastAccessTracked: true);

        Assert.Empty(result.OtherOld);
    }

    [Fact]
    public async Task Opened_13_months_ago_is_old()
    {
        _drive.File(@"Users\you\Downloads\notes.pdf", MB, lastWriteUtc: Now.AddMonths(-20), lastAccessUtc: Now.AddMonths(-13));

        var result = await FindAsync(lastAccessTracked: true);

        Assert.Equal(["notes.pdf"], result.OtherOld.Select(n => n.Name));
        Assert.Equal(Now.AddMonths(-12), result.Cutoff);
        Assert.True(result.UsesLastOpened);
    }

    [Fact]
    public async Task Uses_last_changed_when_last_opened_isnt_tracked()
    {
        _drive.File(@"Users\you\Downloads\notes.pdf", MB, lastWriteUtc: Now.AddMonths(-13), lastAccessUtc: Now.AddDays(-1));

        var untracked = await FindAsync(lastAccessTracked: false);
        var tracked = await FindAsync(lastAccessTracked: true);

        Assert.Single(untracked.OtherOld);
        Assert.False(untracked.UsesLastOpened);
        Assert.Empty(tracked.OtherOld);
    }

    [Fact]
    public async Task Folder_age_is_its_newest_file()
    {
        _drive.File(@"Users\you\Downloads\old-project\a.txt", MB, lastWriteUtc: Now.AddMonths(-20));
        _drive.File(@"Users\you\Downloads\old-project\src\b.txt", MB, lastWriteUtc: Now.AddMonths(-14));
        _drive.File(@"Users\you\Downloads\active-project\a.txt", MB, lastWriteUtc: Now.AddMonths(-20));
        _drive.File(@"Users\you\Downloads\active-project\src\b.txt", MB, lastWriteUtc: Now.AddMonths(-1));

        var result = await FindAsync(lastAccessTracked: false);

        Assert.Equal(["old-project"], result.OtherOld.Select(n => n.Name));
    }

    [Fact]
    public async Task Items_outside_Downloads_are_ignored()
    {
        _drive.File(@"Users\you\Documents\old.pdf", MB, lastWriteUtc: Now.AddMonths(-20));
        _drive.File(@"Users\you\Desktop\SteamSetup.exe", MB, lastWriteUtc: Now.AddMonths(-20));
        _drive.File(@"Users\you\Downloads\Archive\SteamSetup.exe", MB, lastWriteUtc: Now.AddDays(-3));

        var result = await FindAsync(lastAccessTracked: false);

        Assert.Empty(result.Installers);
        Assert.Empty(result.OtherOld);
    }

    [Fact]
    public async Task Windows_own_desktop_ini_is_left_out()
    {
        _drive.File(@"Users\you\Downloads\desktop.ini", 1, lastWriteUtc: Now.AddMonths(-40),
            attributes: FileAttributes.Hidden | FileAttributes.System);

        var result = await FindAsync(lastAccessTracked: false);

        Assert.Empty(result.OtherOld);
    }

    [Fact]
    public async Task Largest_items_come_first()
    {
        _drive.File(@"Users\you\Downloads\small.zip", MB, lastWriteUtc: Now.AddMonths(-20));
        _drive.File(@"Users\you\Downloads\big.iso", 50 * MB, lastWriteUtc: Now.AddMonths(-20));
        _drive.File(@"Users\you\Downloads\vlc-3.0.21-win64.exe", 40 * MB, lastWriteUtc: Now.AddMonths(-2));
        _drive.File(@"Users\you\Downloads\SteamSetup.exe", 2 * MB, lastWriteUtc: Now.AddMonths(-2));

        var result = await FindAsync(lastAccessTracked: false);

        Assert.Equal(["big.iso", "small.zip"], result.OtherOld.Select(n => n.Name));
        Assert.Equal(["vlc-3.0.21-win64.exe", "SteamSetup.exe"], result.Installers.Select(n => n.Name));
    }

    [Fact]
    public async Task A_drive_without_Downloads_finds_nothing()
    {
        var drive = new FakeDrive(@"D:\");
        drive.File(@"Old\backup.zip", MB, lastWriteUtc: Now.AddMonths(-40));

        var result = OldDownloadsFinder.Find(await TestScan.RootOf(drive, new StubLabeler()), TestFolders.You, Apps, Now, true);

        Assert.Empty(result.Installers);
        Assert.Empty(result.OtherOld);
    }

    private async Task<OldDownloads> FindAsync(bool lastAccessTracked) =>
        OldDownloadsFinder.Find(await TestScan.RootOf(_drive, new StubLabeler()), TestFolders.You, Apps, Now, lastAccessTracked);

    // Recycling an online-only file removes the cloud copy and frees nothing here. A folder of them is the same;
    // a folder with some files on this PC still frees those.
    [Fact]
    public async Task Online_only_downloads_are_not_old_downloads()
    {
        const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;
        var old = Now.AddMonths(-20);
        _drive.File(@"Users\you\Downloads\cloud.zip", 0, logicalSize: 50 * MB, lastWriteUtc: old, attributes: RecallOnDataAccess);
        _drive.File(@"Users\you\Downloads\SteamSetup.exe", 0, logicalSize: 2 * MB, lastWriteUtc: old, attributes: RecallOnDataAccess);
        _drive.File(@"Users\you\Downloads\cloud-photos\a.jpg", 0, logicalSize: 5 * MB, lastWriteUtc: old, attributes: RecallOnDataAccess);
        _drive.File(@"Users\you\Downloads\cloud-photos\b.jpg", 0, logicalSize: 5 * MB, lastWriteUtc: old, attributes: FileAttributes.Offline);
        _drive.File(@"Users\you\Downloads\mixed\a.jpg", 0, logicalSize: 5 * MB, lastWriteUtc: old, attributes: RecallOnDataAccess);
        _drive.File(@"Users\you\Downloads\mixed\b.jpg", 5 * MB, lastWriteUtc: old);
        _drive.File(@"Users\you\Downloads\local.zip", 6 * MB, lastWriteUtc: old);

        var result = await FindAsync(lastAccessTracked: false);

        Assert.Empty(result.Installers);
        Assert.Equal(["local.zip", "mixed"], result.OtherOld.Select(n => n.Name));
    }
}
