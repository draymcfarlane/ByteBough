using ByteBough.Core.Scanning;
using ByteBough.Windows.Interop;

namespace ByteBough.Windows.Scanning;

/// <summary>
/// Fast scan: walks the drive's file index, read by the admin helper, instead of listing folders one by one.
/// When there's no index to read (a network folder, a drive that isn't NTFS, no admin permission, or the helper
/// failed), the scan carries on as a standard scan and says why in <see cref="ScanSession.MethodNote"/>.
/// </summary>
public sealed class FastScanner : IFileSystemScanner
{
    private const int MaxPathChars = 32_767;

    private readonly IndexHelperClient _helper;
    private readonly Func<string, bool> _canFastScan;
    private readonly IDirectoryReader _standardReader;
    private readonly Func<string, bool> _goesThroughLink;
    private readonly Func<bool> _helperIsSafe;

    /// <param name="canFastScan">Whether a drive ("C:\") has an index the helper can read; <see cref="CanFastScan"/> in the app.</param>
    /// <param name="helperIsSafe">
    /// Whether the helper may start from where ByteBough runs (<see cref="HelperFolder.IsSafe"/> for an installed copy).
    /// </param>
    public FastScanner(IndexHelperClient helper, Func<string, bool> canFastScan, Func<bool> helperIsSafe)
        : this(helper, canFastScan, new Win32DirectoryReader(), GoesThroughLink, helperIsSafe)
    {
    }

    /// <param name="goesThroughLink"><see cref="GoesThroughLink"/> in the app; tests that aren't about links leave it out.</param>
    internal FastScanner(IndexHelperClient helper, Func<string, bool> canFastScan, IDirectoryReader standardReader,
        Func<string, bool>? goesThroughLink = null, Func<bool>? helperIsSafe = null)
    {
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(canFastScan);
        ArgumentNullException.ThrowIfNull(standardReader);
        _helper = helper;
        _canFastScan = canFastScan;
        _standardReader = standardReader;
        _goesThroughLink = goesThroughLink ?? (_ => false);
        _helperIsSafe = helperIsSafe ?? (() => true);
    }

    /// <summary>NTFS on a fixed or removable drive. False for anything else, including a drive that isn't there.</summary>
    public static bool CanFastScan(string volumeRoot)
    {
        try
        {
            var drive = new DriveInfo(volumeRoot);
            return drive.IsReady && MftReader.CanRead(drive.DriveFormat, drive.DriveType);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    public ScanSession Start(ScanRequest request, ILabeler labeler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var network = IsNetwork(request.RootPath);

        // The index holds full names only, so a short name such as C:\PROGRA~1 is spelled out first.
        var scan = network ? request : request with { RootPath = LongPath(request.RootPath) };
        return DirectoryWalker.Start(scan, labeler, ct => ChooseReaderAsync(scan.RootPath, network, ct), cancellationToken);
    }

    private async Task<ReaderChoice> ChooseReaderAsync(string rootPath, bool network, CancellationToken ct)
    {
        if (network)
        {
            return Standard(FastScanWording.NetworkFolder);
        }

        var volume = Path.GetPathRoot(rootPath)?.ToUpperInvariant();
        if (volume is null || !IndexHelperHost.IsDriveRoot(volume) || !_canFastScan(volume))
        {
            return Standard(FastScanWording.NotSupported);
        }

        if (_goesThroughLink(rootPath))
        {
            return Standard(FastScanWording.LinkedFolder); // the index would describe the wrong place, or nothing
        }

        if (!_helperIsSafe())
        {
            return Standard(FastScanWording.UnsafeInstall); // the helper would run as admin from a folder you can change
        }

        DriveIndexReadResult result;
        try
        {
            result = await _helper.ReadIndexAsync(volume, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return Standard(FastScanWording.Failed); // the scan goes on, standard, whatever went wrong with the helper
        }

        return result is { Status: DriveIndexStatus.Ok, Index: { } index }
            ? new ReaderChoice(index, ScanMethod.Fast, Note: null)
            : Standard(FastScanWording.NoteFor(result.Status) ?? FastScanWording.Failed);
    }

    /// <summary>
    /// True when <paramref name="path"/>, or a folder above it, is a junction, a symbolic link or a mount point: its
    /// contents are somewhere the drive's index doesn't describe there. A OneDrive folder is a reparse point too, but
    /// not a link. A folder that can't be checked counts as a link, since the standard scan is right either way.
    /// </summary>
    internal static bool GoesThroughLink(string path)
    {
        var root = Path.GetPathRoot(path);
        for (var folder = Path.TrimEndingDirectorySeparator(path);
             !string.IsNullOrEmpty(folder) && !string.Equals(folder, root, StringComparison.OrdinalIgnoreCase);
             folder = Path.GetDirectoryName(folder))
        {
            try
            {
                var info = new DirectoryInfo(folder);
                if (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.LinkTarget is not null)
                {
                    return true;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }

        return false;
    }

    private ReaderChoice Standard(string note) => new(_standardReader, ScanMethod.Standard, note);

    /// <summary>"\\server\share\…", or a drive letter mapped to one.</summary>
    private static bool IsNetwork(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return !path.StartsWith(@"\\?\", StringComparison.Ordinal) && !path.StartsWith(@"\\.\", StringComparison.Ordinal);
        }

        try
        {
            return Path.GetPathRoot(path) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static unsafe string LongPath(string path)
    {
        if (!path.Contains('~', StringComparison.Ordinal))
        {
            return path; // only short (8.3) names have a ~, so most paths never touch the disk here
        }

        var buffer = new char[MaxPathChars];
        fixed (char* longPath = buffer)
        {
            var length = NativeMethods.GetLongPathName(path, longPath, (uint)buffer.Length);
            return length is > 0 and < MaxPathChars ? new string(longPath, 0, (int)length) : path;
        }
    }
}
