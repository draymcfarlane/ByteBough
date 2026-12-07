using System.Text.Json;

namespace ByteBough.Core.Tests.Updates;

/// <summary>Builds replies shaped like GitHub's "list releases" API, with only the fields ByteBough reads.</summary>
internal static class ReleasesJson
{
    public const string GitHubFiles = "https://github.com/draymcfarlane/ByteBough/releases/download/";

    public static object Release(
        string tag,
        bool draft = false,
        bool prerelease = false,
        string body = "",
        bool installer = true,
        bool hash = true,
        string? filesFrom = null,
        string? installerUrl = null)
    {
        var folder = (filesFrom ?? GitHubFiles) + tag + "/";
        var assets = new List<object>();
        if (installer)
        {
            assets.Add(new { name = "ByteBough-Setup.exe", browser_download_url = installerUrl ?? folder + "ByteBough-Setup.exe", size = 71_000_000L });
        }

        if (hash)
        {
            assets.Add(new { name = "ByteBough-Setup.exe.sha256", browser_download_url = folder + "ByteBough-Setup.exe.sha256", size = 85L });
        }

        return new
        {
            tag_name = tag,
            draft,
            prerelease,
            body,
            html_url = "https://github.com/draymcfarlane/ByteBough/releases/tag/" + tag,
            assets,
        };
    }

    public static string Of(params object[] releases) => JsonSerializer.Serialize(releases);
}
