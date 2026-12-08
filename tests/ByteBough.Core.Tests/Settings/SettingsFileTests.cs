using ByteBough.Core.Cleanup;
using ByteBough.Core.Settings;

namespace ByteBough.Core.Tests.Settings;

public class SettingsFileTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{not json")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    [InlineData("{}")]
    [InlineData("{\"saveFullResults\": \"yes please\"}")]
    public void Empty_or_corrupt_json_gives_defaults(string json)
    {
        var settings = SettingsFile.Load(json);

        Assert.True(settings.SaveFullResults);
        Assert.Null(settings.ResultsFolder);
    }

    [Fact]
    public void Settings_round_trip()
    {
        var settings = new AppSettings(SaveFullResults: false, ResultsFolder: @"D:\Scans");

        Assert.Equal(settings, SettingsFile.Load(SettingsFile.ToJson(settings)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"saveFullResults\": false, \"resultsFolder\": \"D:\\\\Scans\"}")]
    public void Old_settings_files_check_for_updates(string json)
    {
        Assert.True(SettingsFile.Load(json).CheckForUpdates);
    }

    [Fact]
    public void Turning_update_checks_off_is_kept()
    {
        var settings = new AppSettings(CheckForUpdates: false);

        Assert.False(SettingsFile.Load(SettingsFile.ToJson(settings)).CheckForUpdates);
    }

    [Fact]
    public void Blank_folder_means_the_default_folder()
    {
        Assert.Null(SettingsFile.Load("{\"resultsFolder\": \"  \"}").ResultsFolder);
    }

    [Fact]
    public void Settings_from_before_phase_3_get_the_new_defaults()
    {
        var settings = SettingsFile.Load("{\"saveFullResults\": false}");

        Assert.False(settings.SaveFullResults);
        Assert.False(settings.FastScan);
        Assert.Empty(settings.NeverScan);
        Assert.Empty(settings.MineFolders);
        Assert.Equal(CleanupDestination.RecycleBin, settings.DefaultDestination);
        Assert.Null(settings.DefaultFolder);
        Assert.True(settings.SkipTooBigForRecycleBin);
        Assert.Equal(ThemeChoice.System, settings.Theme);
        Assert.False(settings.FirstRunDone);
    }

    [Fact]
    public void New_settings_round_trip()
    {
        var settings = new AppSettings(SaveFullResults: false)
        {
            FastScan = true,
            NeverScan = [@"E:\Recording\Raw"],
            MineFolders = [@"C:\Users\you\Projects", @"D:\Music"],
            DefaultDestination = CleanupDestination.Folder,
            DefaultFolder = @"E:\Archive",
            SkipTooBigForRecycleBin = false,
            Theme = ThemeChoice.Light,
            FirstRunDone = true,
        };

        var loaded = SettingsFile.Load(SettingsFile.ToJson(settings));

        Assert.False(loaded.SaveFullResults);
        Assert.True(loaded.FastScan);
        Assert.Equal([@"E:\Recording\Raw"], loaded.NeverScan);
        Assert.Equal([@"C:\Users\you\Projects", @"D:\Music"], loaded.MineFolders);
        Assert.Equal(CleanupDestination.Folder, loaded.DefaultDestination);
        Assert.Equal(@"E:\Archive", loaded.DefaultFolder);
        Assert.False(loaded.SkipTooBigForRecycleBin);
        Assert.Equal(ThemeChoice.Light, loaded.Theme);
        Assert.True(loaded.FirstRunDone);
    }

    [Fact]
    public void Folder_lists_drop_blanks_and_repeats()
    {
        var settings = SettingsFile.Load("""
            { "neverScan": ["E:\\Raw", "", "e:\\raw\\", "C:\\x", "  "], "mineFolders": null }
            """);

        Assert.Equal([@"E:\Raw", @"C:\x"], settings.NeverScan);
        Assert.Empty(settings.MineFolders);
    }

    [Theory]
    [InlineData("{\"defaultDestination\": \"Folder\", \"saveFullResults\": false}")]
    [InlineData("{\"defaultDestination\": \"Folder\", \"defaultFolder\": \"   \", \"saveFullResults\": false}")]
    public void A_folder_destination_without_a_folder_is_the_Recycle_Bin(string json)
    {
        var settings = SettingsFile.Load(json);

        Assert.Equal(CleanupDestination.RecycleBin, settings.DefaultDestination);
        Assert.Null(settings.DefaultFolder);
        // Catches reading the file as damaged (all defaults) instead of fixing just the destination.
        Assert.False(settings.SaveFullResults);
    }

    [Fact]
    public void Choices_are_saved_as_words()
    {
        var json = SettingsFile.ToJson(new AppSettings
        {
            DefaultDestination = CleanupDestination.Folder,
            DefaultFolder = @"E:\Archive",
            Theme = ThemeChoice.Light,
        });

        // Words keep settings.json readable, and survive the enums being reordered.
        Assert.Contains("\"defaultDestination\": \"Folder\"", json);
        Assert.Contains("\"theme\": \"Light\"", json);
    }

    [Fact]
    public void An_unknown_theme_keeps_the_other_settings()
    {
        var settings = SettingsFile.Load("{\"theme\": \"purple\", \"saveFullResults\": false, \"fastScan\": true}");

        Assert.Equal(ThemeChoice.System, settings.Theme);
        Assert.False(settings.SaveFullResults);
        Assert.True(settings.FastScan);
    }
}
