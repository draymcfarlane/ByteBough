namespace ByteBough.Core.Updates;

/// <summary>Where releases are listed, and where their files must be downloaded from.</summary>
public sealed record UpdateFeed(Uri ReleasesUrl, string FilesPrefix)
{
    public static UpdateFeed GitHub { get; } = new(
        new Uri("https://api.github.com/repos/draymcfarlane/ByteBough/releases?per_page=30"),
        "https://github.com/draymcfarlane/ByteBough/releases/download/");

    /// <summary>The environment variable that points ByteBough at a test feed on this PC.</summary>
    public const string OverrideVariable = "BYTEBOUGH_UPDATE_FEED";

    /// <summary>
    /// A test feed for trying updates on this PC. Only http://localhost or http://127.0.0.1 is accepted, and its
    /// files must come from that same address. Anything else (including nothing) means GitHub.
    /// </summary>
    public static UpdateFeed FromOverride(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var url)
            || url.Scheme != Uri.UriSchemeHttp
            || !(url.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || url.Host == "127.0.0.1"))
        {
            return GitHub;
        }

        return new UpdateFeed(url, url.GetLeftPart(UriPartial.Authority) + "/");
    }
}
