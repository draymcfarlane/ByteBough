using System.Net;
using System.Security.Cryptography;
using ByteBough.Core.Tests.Fakes;
using ByteBough.Core.Updates;
using static ByteBough.Core.Tests.Updates.AppVersionTests;

namespace ByteBough.Core.Tests.Updates;

public class UpdateDownloaderTests
{
    private static readonly byte[] Installer = Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7)).ToArray();

    private static readonly UpdateOffer Offer = new(
        V("0.2.0"),
        new Uri(ReleasesJson.GitHubFiles + "v0.2.0/ByteBough-Setup.exe"),
        new Uri(ReleasesJson.GitHubFiles + "v0.2.0/ByteBough-Setup.exe.sha256"),
        new Uri("https://github.com/draymcfarlane/ByteBough/releases/tag/v0.2.0"),
        Installer.Length,
        []);

    private static string HashLine(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes)) + "  ByteBough-Setup.exe\n";

    /// <summary>Serves the hash file and the installer. The installer's bytes come through <paramref name="installerStream"/> when given.</summary>
    private static FakeHttpHandler Serving(byte[] installer, Func<Stream>? installerStream = null) =>
        FakeHttpHandler.Serving(new Dictionary<Uri, Func<HttpContent>>
        {
            [Offer.HashUrl] = () => new StringContent(HashLine(Installer)),
            [Offer.InstallerUrl] = () =>
            {
                var content = new StreamContent(installerStream?.Invoke() ?? new MemoryStream(installer));
                content.Headers.ContentLength = installer.Length;
                return content;
            },
        });

    [Fact]
    public async Task Matching_download_returns_the_installer()
    {
        using var temp = new TempFolder();
        var downloader = new UpdateDownloader(new HttpClient(Serving(Installer)));

        var path = await downloader.DownloadAsync(Offer, temp.Path, null, TestContext.Current.CancellationToken);

        Assert.Equal(temp.Sub("ByteBough-Setup-0.2.0.exe"), path);
        Assert.Equal(Installer, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Single(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public async Task Damaged_download_is_deleted_and_reported()
    {
        using var temp = new TempFolder();
        var damaged = (byte[])Installer.Clone();
        damaged[150_000] ^= 0xFF;
        var downloader = new UpdateDownloader(new HttpClient(Serving(damaged)));

        var error = await Assert.ThrowsAsync<UpdateDownloadException>(
            () => downloader.DownloadAsync(Offer, temp.Path, null, TestContext.Current.CancellationToken));

        Assert.Equal(UpdateDownloader.HashMismatchMessage, error.Message);
        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public async Task Progress_counts_up_to_the_full_size()
    {
        using var temp = new TempFolder();
        var progress = new ListProgress<DownloadProgress>();
        var downloader = new UpdateDownloader(new HttpClient(Serving(Installer)));

        await downloader.DownloadAsync(Offer, temp.Path, progress, TestContext.Current.CancellationToken);

        Assert.True(progress.Reports.Count > 1);
        Assert.All(progress.Reports, p => Assert.Equal(Installer.Length, p.TotalBytes));
        Assert.Equal(progress.Reports.Select(p => p.BytesReceived).Order(), progress.Reports.Select(p => p.BytesReceived));
        Assert.Equal(new DownloadProgress(Installer.Length, Installer.Length), progress.Reports[^1]);
    }

    [Fact]
    public async Task Cancel_leaves_no_partial_file()
    {
        using var temp = new TempFolder();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var downloader = new UpdateDownloader(new HttpClient(Serving(Installer, () => new InterruptedStream(Installer, cts.Cancel))));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => downloader.DownloadAsync(Offer, temp.Path, null, cts.Token));

        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public async Task Dropped_connection_leaves_no_partial_file()
    {
        using var temp = new TempFolder();
        var downloader = new UpdateDownloader(new HttpClient(Serving(
            Installer,
            () => new InterruptedStream(Installer, () => throw new IOException("The response ended prematurely.")))));

        var error = await Assert.ThrowsAsync<UpdateDownloadException>(
            () => downloader.DownloadAsync(Offer, temp.Path, null, TestContext.Current.CancellationToken));

        Assert.Equal(UpdateDownloader.DownloadFailedMessage, error.Message);
        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public async Task Missing_file_or_no_connection_is_reported()
    {
        using var temp = new TempFolder();
        var missing = new UpdateDownloader(new HttpClient(FakeHttpHandler.Text("Not Found", HttpStatusCode.NotFound)));
        var offline = new UpdateDownloader(new HttpClient(new FakeHttpHandler((_, _) => throw new HttpRequestException("No such host is known."))));

        foreach (var downloader in new[] { missing, offline })
        {
            var error = await Assert.ThrowsAsync<UpdateDownloadException>(
                () => downloader.DownloadAsync(Offer, temp.Path, null, TestContext.Current.CancellationToken));
            Assert.Equal(UpdateDownloader.DownloadFailedMessage, error.Message);
        }

        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public async Task Older_downloads_are_cleared_first()
    {
        using var temp = new TempFolder();
        await File.WriteAllTextAsync(temp.Sub("ByteBough-Setup-0.1.9.exe"), "old", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(temp.Sub("ByteBough-Setup-0.2.0.exe.part"), "half", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(temp.Sub("keep-me.txt"), "not ours", TestContext.Current.CancellationToken);
        var downloader = new UpdateDownloader(new HttpClient(Serving(Installer)));

        await downloader.DownloadAsync(Offer, temp.Path, null, TestContext.Current.CancellationToken);

        Assert.Equal(
            ["ByteBough-Setup-0.2.0.exe", "keep-me.txt"],
            Directory.GetFiles(temp.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    /// <summary>Hands out the first 64 KB, then runs <paramref name="interrupt"/> (cancel, or throw like a dropped connection).</summary>
    private sealed class InterruptedStream(byte[] bytes, Action interrupt) : MemoryStream(bytes)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Position >= 65_536)
            {
                interrupt();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return await base.ReadAsync(buffer[..Math.Min(buffer.Length, 65_536)], cancellationToken);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}
