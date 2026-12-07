using ByteBough.Core.Updates;
using static ByteBough.Core.Tests.Updates.AppVersionTests;
using static ByteBough.Core.Tests.Updates.ReleasesJson;

namespace ByteBough.Core.Tests.Updates;

public class UpdateFinderTests
{
    private static readonly AppVersion Installed = V("0.1.1");

    [Fact]
    public void Newest_newer_release_with_both_files_is_offered()
    {
        var json = Of(Release("v0.2.0"), Release("v0.3.0"), Release("v0.1.1"), Release("v0.1.0"));

        var result = UpdateFinder.Find(json, Installed);

        Assert.Equal(UpdateCheckOutcome.Available, result.Outcome);
        var offer = Assert.IsType<UpdateOffer>(result.Offer);
        Assert.Equal(V("0.3.0"), offer.Version);
        Assert.Equal(new Uri(GitHubFiles + "v0.3.0/ByteBough-Setup.exe"), offer.InstallerUrl);
        Assert.Equal(new Uri(GitHubFiles + "v0.3.0/ByteBough-Setup.exe.sha256"), offer.HashUrl);
        Assert.Equal(new Uri("https://github.com/draymcfarlane/ByteBough/releases/tag/v0.3.0"), offer.ReleasePage);
        Assert.Equal(71_000_000L, offer.InstallerSize);
    }

    [Fact]
    public void Drafts_and_prereleases_are_never_offered()
    {
        var json = Of(
            Release("v0.4.0", draft: true),
            Release("v0.3.0", prerelease: true),
            Release("v0.2.1-beta.1"),
            Release("v0.2.0"));

        var offer = UpdateFinder.Find(json, Installed).Offer;

        Assert.Equal(V("0.2.0"), offer?.Version);
        Assert.Equal([V("0.2.0")], offer!.Notes.Select(n => n.Version));
    }

    [Fact]
    public void Release_missing_its_hash_file_is_passed_over()
    {
        Assert.Equal(V("0.2.0"), UpdateFinder.Find(Of(Release("v0.3.0", hash: false), Release("v0.2.0")), Installed).Offer?.Version);
        Assert.Equal(UpdateCheckOutcome.UpToDate, UpdateFinder.Find(Of(Release("v0.3.0", installer: false)), Installed).Outcome);
    }

    [Fact]
    public void Same_or_older_version_is_up_to_date()
    {
        var result = UpdateFinder.Find(Of(Release("v0.1.1"), Release("v0.1.0")), Installed);

        Assert.Equal(UpdateCheckOutcome.UpToDate, result.Outcome);
        Assert.Null(result.Offer);
        Assert.Equal(UpdateCheckOutcome.UpToDate, UpdateFinder.Find("[]", Installed).Outcome);
    }

    [Fact]
    public void Notes_list_every_newer_version_newest_first()
    {
        var json = Of(Release("v0.2.0", body: "Two"), Release("v0.3.0", body: "## Three"), Release("v0.1.1", body: "Old"));

        var notes = UpdateFinder.Find(json, Installed).Offer!.Notes;

        Assert.Equal([V("0.3.0"), V("0.2.0")], notes.Select(n => n.Version));
        Assert.Equal(["Three", "Two"], notes.Select(n => n.Text));
    }

    [Theory]
    [InlineData("https://evil.example/ByteBough-Setup.exe")]
    [InlineData("https://github.com/someone-else/ByteBough/releases/download/v0.3.0/ByteBough-Setup.exe")]
    [InlineData("http://github.com/draymcfarlane/ByteBough/releases/download/v0.3.0/ByteBough-Setup.exe")]
    [InlineData("https://github.com/draymcfarlane/ByteBough/releases/download/../../../evil/x/releases/download/v0.3.0/ByteBough-Setup.exe")]
    [InlineData("https://github.com@evil.example/draymcfarlane/ByteBough/releases/download/v0.3.0/ByteBough-Setup.exe")]
    [InlineData("https://github.com/draymcfarlane/ByteBough/releases/download.evil/v0.3.0/ByteBough-Setup.exe")]
    [InlineData("not a link")]
    public void Files_hosted_anywhere_else_are_refused(string installerUrl)
    {
        var result = UpdateFinder.Find(Of(Release("v0.3.0", installerUrl: installerUrl)), Installed);

        Assert.Equal(UpdateCheckOutcome.UpToDate, result.Outcome);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{not json")]
    [InlineData("{\"message\": \"API rate limit exceeded\"}")]
    [InlineData("null")]
    [InlineData("42")]
    public void Garbled_reply_is_a_failed_check_not_a_crash(string json)
    {
        var result = UpdateFinder.Find(json, Installed);

        Assert.Equal(UpdateCheckOutcome.Failed, result.Outcome);
        Assert.Equal(UpdateFinder.CheckFailedMessage, result.Message);
    }

    [Fact]
    public void Odd_entries_in_the_list_are_skipped()
    {
        var json = "[1, \"x\", {}, {\"tag_name\": 5}, {\"tag_name\": \"v0.5.0\", \"assets\": \"none\"}, " + Of(Release("v0.2.0"))[1..];

        Assert.Equal(V("0.2.0"), UpdateFinder.Find(json, Installed).Offer?.Version);
    }

    [Fact]
    public void Development_build_is_never_offered_an_update()
    {
        var result = UpdateFinder.Find(Of(Release("v9.0.0")), AppVersion.Development);

        Assert.Equal(UpdateCheckOutcome.DevelopmentBuild, result.Outcome);
        Assert.Null(result.Offer);
    }

    [Fact]
    public void Test_feed_files_must_come_from_the_test_feed()
    {
        var feed = UpdateFeed.FromOverride("http://localhost:8765/releases.json");

        Assert.Equal(V("0.3.0"), UpdateFinder.Find(Of(Release("v0.3.0", filesFrom: "http://localhost:8765/")), Installed, feed).Offer?.Version);
        Assert.Equal(UpdateCheckOutcome.UpToDate, UpdateFinder.Find(Of(Release("v0.3.0")), Installed, feed).Outcome);
    }
}
