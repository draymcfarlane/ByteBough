using System.Diagnostics;
using System.Reflection;
using ByteBough.Core.Updates;
using ByteBough.Windows.Updates;

namespace ByteBough.App.Services;

/// <summary>
/// Checks GitHub Releases for a newer ByteBough, downloads it and hands over to Setup.
/// The only thing sent is the app's version (in the User-Agent); file names and paths never leave this PC.
/// </summary>
public sealed class UpdateService : IDisposable
{
    /// <summary>Where downloaded installers go. It only ever holds ByteBough's own downloads.</summary>
    public static readonly string DownloadFolder = Path.Combine(Path.GetTempPath(), "ByteBough-Update");

    // One HttpClient for the whole run, as .NET recommends. Its timeout covers the check and the small
    // hash file; the installer itself streams for as long as it takes (it can be cancelled).
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly UpdateChecker _checker;
    private readonly UpdateDownloader _downloader;
    private InstallKind? _installKind;

    public UpdateService()
    {
        // BYTEBOUGH_UPDATE_FEED points at a test feed, but only on this PC (localhost); otherwise it's GitHub.
        var feed = UpdateFeed.FromOverride(Environment.GetEnvironmentVariable(UpdateFeed.OverrideVariable));
        _checker = new UpdateChecker(_http, feed);
        _downloader = new UpdateDownloader(_http);
        Installed = ReadInstalledVersion();
    }

    /// <summary>This copy's version, as stamped by the build (0.0.0-dev for a plain local build).</summary>
    public AppVersion Installed { get; }

    /// <summary>Per-user, everyone, or not installed by Setup. Read from the registry the first time it's needed.</summary>
    public InstallKind InstallKind => _installKind ??= InstalledCopy.Detect();

    public Task<UpdateCheckResult> CheckAsync(CancellationToken ct) => _checker.CheckAsync(Installed, ct);

    public Task<string> DownloadAsync(UpdateOffer offer, IProgress<DownloadProgress> progress, CancellationToken ct) =>
        _downloader.DownloadAsync(offer, DownloadFolder, progress, ct);

    /// <summary>
    /// Starts Setup silently for the same scope as this install. ByteBough must close straight after:
    /// Setup replaces its files and then opens it again.
    /// </summary>
    /// <exception cref="System.ComponentModel.Win32Exception">Setup couldn't be started.</exception>
    public void StartInstaller(string installerPath)
    {
        var arguments = UpdateInstall.Arguments(InstallKind, Path.Combine(DownloadFolder, "setup.log"));

        // UseShellExecute lets Setup show the Windows admin prompt when the install is for everyone.
        using var setup = Process.Start(new ProcessStartInfo(installerPath, arguments)
        {
            UseShellExecute = true,
            WorkingDirectory = DownloadFolder,
        });
    }

    public void Dispose() => _http.Dispose();

    private static AppVersion ReadInstalledVersion()
    {
        // The informational version is what -p:Version= sets, plus "+<commit>" which AppVersion ignores.
        var text = typeof(UpdateService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return AppVersion.TryParse(text, out var version) ? version : AppVersion.Development;
    }
}
