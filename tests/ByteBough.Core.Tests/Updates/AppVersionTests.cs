using ByteBough.Core.Updates;

namespace ByteBough.Core.Tests.Updates;

public class AppVersionTests
{
    internal static AppVersion V(string text)
    {
        Assert.True(AppVersion.TryParse(text, out var version), $"'{text}' should parse");
        return version;
    }

    [Theory]
    [InlineData("v0.2.0", 0, 2, 0, null)]
    [InlineData("0.2.0", 0, 2, 0, null)]
    [InlineData("1.10.3-ci.42", 1, 10, 3, "ci.42")]
    [InlineData("0.2.0+abc", 0, 2, 0, null)]
    [InlineData(" V2.0.1 ", 2, 0, 1, null)]
    [InlineData("0.0.0-dev+5f2c", 0, 0, 0, "dev")]
    public void Parses_tags_and_plain_versions(string text, int major, int minor, int patch, string? prerelease)
    {
        Assert.Equal(new AppVersion(major, minor, patch, prerelease), V(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v1")]
    [InlineData("1.2")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3.4")]
    [InlineData("-1.2.3")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-a..b")]
    [InlineData("1.2.3-ci 4")]
    [InlineData("latest")]
    public void Rejects_bad_versions(string? text)
    {
        Assert.False(AppVersion.TryParse(text, out _));
    }

    [Fact]
    public void Orders_by_number_not_text()
    {
        Assert.True(V("0.10.0") > V("0.9.0"));
        Assert.True(V("1.0.0") > V("0.99.99"));
        Assert.True(V("0.2.1") > V("0.2.0"));
        Assert.True(V("0.2.0") >= V("v0.2.0"));
    }

    [Fact]
    public void A_prerelease_is_older_than_its_release()
    {
        Assert.True(V("0.2.0-ci.5") < V("0.2.0"));
        Assert.True(V("0.2.0-ci.5") > V("0.1.9"));
        Assert.True(V("0.2.0-ci.10") > V("0.2.0-ci.9"));
        Assert.True(V("0.2.0-beta") > V("0.2.0-alpha"));
    }

    [Fact]
    public void Only_0_0_0_dev_is_a_development_build()
    {
        Assert.True(V("0.0.0-dev").IsDevelopmentBuild);
        Assert.True(AppVersion.Development.IsDevelopmentBuild);
        Assert.False(V("0.0.0-ci.5").IsDevelopmentBuild);
        Assert.False(V("0.0.0").IsDevelopmentBuild);
        Assert.False(V("0.1.0").IsDevelopmentBuild);
    }

    [Fact]
    public void Prints_without_the_v()
    {
        Assert.Equal("1.2.3-ci.4", V("v1.2.3-ci.4").ToString());
        Assert.Equal("0.2.0", V("v0.2.0+abc").ToString());
    }
}
