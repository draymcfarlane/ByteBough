using System.Text.Json;

namespace ByteBough.Core.Updates;

/// <summary>Picks the update to offer from GitHub's list of releases. Never throws on a bad reply.</summary>
public static class UpdateFinder
{
    public const string InstallerName = "ByteBough-Setup.exe";
    public const string HashName = InstallerName + ".sha256";
    public const string CheckFailedMessage = "Couldn't check for updates. Check your connection and try again.";

    private const string ReleasesPage = "https://github.com/draymcfarlane/ByteBough/releases";

    public static UpdateCheckResult Find(string releasesJson, AppVersion installed, UpdateFeed? feed = null)
    {
        if (installed.IsDevelopmentBuild)
        {
            return new UpdateCheckResult(UpdateCheckOutcome.DevelopmentBuild);
        }

        List<Release> releases;
        try
        {
            using var document = JsonDocument.Parse(releasesJson);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return Failed();
            }

            releases = [.. document.RootElement.EnumerateArray()
                .Select(element => ReadRelease(element, feed ?? UpdateFeed.GitHub))
                .OfType<Release>()
                .Where(r => r.Version > installed)
                .OrderByDescending(r => r.Version)];
        }
        catch (JsonException)
        {
            return Failed();
        }

        var newest = releases.FirstOrDefault(r => r.Installer is not null && r.Hash is not null);
        if (newest is null)
        {
            return new UpdateCheckResult(UpdateCheckOutcome.UpToDate);
        }

        var notes = releases
            .Where(r => r.Version <= newest.Version)
            .Select(r => new ReleaseNote(r.Version, ReleaseNotesText.ToPlainText(r.Body)))
            .ToList();

        var offer = new UpdateOffer(newest.Version, newest.Installer!, newest.Hash!, newest.Page, newest.InstallerSize, notes);
        return new UpdateCheckResult(UpdateCheckOutcome.Available, offer);
    }

    private static UpdateCheckResult Failed() => new(UpdateCheckOutcome.Failed, Message: CheckFailedMessage);

    /// <summary>A full release with a version tag, or null for drafts, pre-releases and anything unreadable.</summary>
    private static Release? ReadRelease(JsonElement element, UpdateFeed feed)
    {
        if (element.ValueKind != JsonValueKind.Object
            || IsTrue(element, "draft")
            || IsTrue(element, "prerelease")
            || !AppVersion.TryParse(ReadString(element, "tag_name"), out var version)
            || version.Prerelease is not null)
        {
            return null;
        }

        Uri? installer = null, hash = null;
        long installerSize = 0;
        if (element.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray().Where(a => a.ValueKind == JsonValueKind.Object))
            {
                var url = TrustedUrl(ReadString(asset, "browser_download_url"), feed);
                switch (ReadString(asset, "name"))
                {
                    case InstallerName:
                        installer = url;
                        installerSize = asset.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0;
                        break;
                    case HashName:
                        hash = url;
                        break;
                }
            }
        }

        var page = ReadString(element, "html_url") is { } html && html.StartsWith(ReleasesPage + "/", StringComparison.OrdinalIgnoreCase)
            ? new Uri(html)
            : new Uri(ReleasesPage);

        return new Release(version, installer, hash, installerSize, page, ReadString(element, "body") ?? "");
    }

    /// <summary>
    /// The link, if it points inside the feed's own release files. The check runs on the parsed link,
    /// so tricks like "/../" or "github.com@elsewhere" are already resolved when it's compared.
    /// </summary>
    private static Uri? TrustedUrl(string? text, UpdateFeed feed) =>
        Uri.TryCreate(text, UriKind.Absolute, out var url)
        && url.AbsoluteUri.StartsWith(feed.FilesPrefix, StringComparison.OrdinalIgnoreCase)
            ? url
            : null;

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool IsTrue(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private sealed record Release(AppVersion Version, Uri? Installer, Uri? Hash, long InstallerSize, Uri Page, string Body);
}
