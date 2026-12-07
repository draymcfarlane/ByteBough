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

    [Fact]
    public void Blank_folder_means_the_default_folder()
    {
        Assert.Null(SettingsFile.Load("{\"resultsFolder\": \"  \"}").ResultsFolder);
    }
}
