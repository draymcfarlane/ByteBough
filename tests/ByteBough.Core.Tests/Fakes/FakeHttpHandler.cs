using System.Net;

namespace ByteBough.Core.Tests.Fakes;

/// <summary>
/// Stands in for the network: HttpClient hands every request to its handler, and this one answers
/// from the test instead of going online. It also keeps the requests so tests can check what was sent.
/// </summary>
internal sealed class FakeHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    /// <summary>Answers each address in <paramref name="files"/> with its content, and anything else with 404.</summary>
    public static FakeHttpHandler Serving(IReadOnlyDictionary<Uri, Func<HttpContent>> files) =>
        new((request, _) => Task.FromResult(
            files.TryGetValue(request.RequestUri!, out var content)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = content() }
                : new HttpResponseMessage(HttpStatusCode.NotFound)));

    public static FakeHttpHandler Text(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) }));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return respond(request, cancellationToken);
    }
}

/// <summary>An IProgress that records every report straight away, in order (Progress&lt;T&gt; reports later, on another thread).</summary>
internal sealed class ListProgress<T> : IProgress<T>
{
    public List<T> Reports { get; } = [];

    public void Report(T value) => Reports.Add(value);
}
