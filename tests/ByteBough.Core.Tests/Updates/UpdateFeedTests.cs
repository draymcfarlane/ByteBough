using ByteBough.Core.Updates;

namespace ByteBough.Core.Tests.Updates;

public class UpdateFeedTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_override_uses_GitHub(string? value)
    {
        Assert.Equal(UpdateFeed.GitHub, UpdateFeed.FromOverride(value));
        Assert.Equal("https://github.com/draymcfarlane/ByteBough/releases/download/", UpdateFeed.GitHub.FilesPrefix);
    }

    [Theory]
    [InlineData("http://localhost:8765/releases.json", "http://localhost:8765/")]
    [InlineData("http://127.0.0.1:9000/r", "http://127.0.0.1:9000/")]
    public void Localhost_override_is_used_with_its_own_files(string value, string filesPrefix)
    {
        var feed = UpdateFeed.FromOverride(value);

        Assert.Equal(new Uri(value), feed.ReleasesUrl);
        Assert.Equal(filesPrefix, feed.FilesPrefix);
    }

    [Theory]
    [InlineData("https://evil.example/releases.json")]
    [InlineData("http://localhost.evil.example/r")]
    [InlineData("http://192.168.1.5/r")]
    [InlineData("https://localhost/r")]
    [InlineData("ftp://localhost/r")]
    [InlineData("file:///C:/releases.json")]
    [InlineData("not a link")]
    public void Other_addresses_are_ignored(string value)
    {
        Assert.Equal(UpdateFeed.GitHub, UpdateFeed.FromOverride(value));
    }
}
