using System.Net;
using ByteBough.Core.Tests.Fakes;
using ByteBough.Core.Updates;
using static ByteBough.Core.Tests.Updates.AppVersionTests;
using static ByteBough.Core.Tests.Updates.ReleasesJson;

namespace ByteBough.Core.Tests.Updates;

public class UpdateCheckerTests
{
    [Fact]
    public async Task Asks_GitHub_with_nothing_but_the_version()
    {
        var handler = FakeHttpHandler.Text(Of(Release("v0.2.0")));
        var checker = new UpdateChecker(new HttpClient(handler), UpdateFeed.GitHub);

        var result = await checker.CheckAsync(V("0.1.1"), TestContext.Current.CancellationToken);

        Assert.Equal(V("0.2.0"), result.Offer?.Version);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(new Uri("https://api.github.com/repos/draymcfarlane/ByteBough/releases?per_page=30"), request.RequestUri);
        Assert.Equal("ByteBough/0.1.1", request.Headers.UserAgent.ToString());
        Assert.Equal(["Accept", "User-Agent"], request.Headers.Select(h => h.Key).Order(StringComparer.Ordinal));
        Assert.Null(request.Content);
    }

    [Fact]
    public async Task Development_build_makes_no_request()
    {
        var handler = FakeHttpHandler.Text(Of(Release("v0.2.0")));
        var checker = new UpdateChecker(new HttpClient(handler), UpdateFeed.GitHub);

        var result = await checker.CheckAsync(AppVersion.Development, TestContext.Current.CancellationToken);

        Assert.Equal(UpdateCheckOutcome.DevelopmentBuild, result.Outcome);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task No_connection_an_error_reply_or_no_answer_is_a_failed_check()
    {
        var handlers = new[]
        {
            new FakeHttpHandler((_, _) => throw new HttpRequestException("No such host is known.")),
            FakeHttpHandler.Text("{\"message\": \"API rate limit exceeded\"}", HttpStatusCode.Forbidden),
            new FakeHttpHandler(async (_, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }),
        };

        foreach (var handler in handlers)
        {
            var checker = new UpdateChecker(new HttpClient(handler), UpdateFeed.GitHub, timeout: TimeSpan.FromMilliseconds(100));

            var result = await checker.CheckAsync(V("0.1.1"), TestContext.Current.CancellationToken);

            Assert.Equal(UpdateCheckOutcome.Failed, result.Outcome);
            Assert.Equal(UpdateFinder.CheckFailedMessage, result.Message);
        }
    }
}
