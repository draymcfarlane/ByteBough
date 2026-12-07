using System.Net.Http.Headers;

namespace ByteBough.Core.Updates;

/// <summary>
/// Asks the release feed (GitHub) for its list of releases. The request carries the app's version
/// in its User-Agent and nothing else: no files, names, paths or IDs.
/// </summary>
public sealed class UpdateChecker(HttpClient http, UpdateFeed feed, TimeSpan? timeout = null)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Never throws for network trouble: that comes back as a failed check.</summary>
    public async Task<UpdateCheckResult> CheckAsync(AppVersion installed, CancellationToken ct)
    {
        if (installed.IsDevelopmentBuild)
        {
            return new UpdateCheckResult(UpdateCheckOutcome.DevelopmentBuild);
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(timeout ?? DefaultTimeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, feed.ReleasesUrl);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("ByteBough", installed.ToString()));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await http.SendAsync(request, timeoutSource.Token);
            if (!response.IsSuccessStatusCode)
            {
                return Failed();
            }

            return UpdateFinder.Find(await response.Content.ReadAsStringAsync(timeoutSource.Token), installed, feed);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return Failed();
        }
    }

    private static UpdateCheckResult Failed() => new(UpdateCheckOutcome.Failed, Message: UpdateFinder.CheckFailedMessage);
}
