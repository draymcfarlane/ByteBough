using System.Security.Cryptography;

namespace ByteBough.Core.Updates;

public readonly record struct DownloadProgress(long BytesReceived, long TotalBytes);

/// <summary>A download that didn't give a usable installer. The message is ready to show.</summary>
public sealed class UpdateDownloadException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>
/// Downloads an update's installer and checks it against the release's SHA-256 before handing it over.
/// Only a file whose hash matches is ever left in the folder; anything else is deleted on the way out.
/// </summary>
public sealed class UpdateDownloader(HttpClient http)
{
    public const string DownloadFailedMessage = "Couldn't download the update. Check your connection and try again.";
    public const string HashMismatchMessage = "The download didn't match the release, so it wasn't installed. Try again.";

    private const string FilePrefix = "ByteBough-Setup-";

    /// <summary>Returns the path of the checked installer, ByteBough-Setup-&lt;version&gt;.exe in <paramref name="folder"/>.</summary>
    /// <exception cref="UpdateDownloadException">The download failed or didn't match its hash.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public async Task<string> DownloadAsync(UpdateOffer offer, string folder, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        ClearOldDownloads(folder);

        var installerPath = Path.Combine(folder, FilePrefix + offer.Version + ".exe");
        var partPath = installerPath + ".part";
        try
        {
            var expectedHash = Sha256File.ParseHash(await http.GetStringAsync(offer.HashUrl, ct))
                ?? throw new UpdateDownloadException(DownloadFailedMessage);

            using var response = await http.GetAsync(offer.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? offer.InstallerSize;

            // Hash the bytes as they arrive, so the file isn't read a second time.
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var source = await response.Content.ReadAsStreamAsync(ct))
            await using (var target = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81_920, useAsync: true))
            {
                var buffer = new byte[81_920];
                long received = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                    hash.AppendData(buffer, 0, read);
                    received += read;
                    progress?.Report(new DownloadProgress(received, Math.Max(total, received)));
                }
            }

            if (Convert.ToHexStringLower(hash.GetHashAndReset()) != expectedHash)
            {
                throw new UpdateDownloadException(HashMismatchMessage);
            }

            File.Move(partPath, installerPath, overwrite: true);
            return installerPath;
        }
        catch (Exception ex)
        {
            DeleteQuietly(partPath);

            if (ex is UpdateDownloadException || (ex is OperationCanceledException && ct.IsCancellationRequested))
            {
                throw;
            }

            if (ex is HttpRequestException or IOException or OperationCanceledException)
            {
                throw new UpdateDownloadException(DownloadFailedMessage, ex);
            }

            throw;
        }
    }

    /// <summary>Removes earlier installers and half-downloads. Only ByteBough-Setup-*.exe(.part) files are touched.</summary>
    private static void ClearOldDownloads(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, FilePrefix + "*"))
        {
            if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".exe.part", StringComparison.OrdinalIgnoreCase))
            {
                DeleteQuietly(file);
            }
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left in ByteBough's own temp folder; the next download clears it.
        }
    }
}
