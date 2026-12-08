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

    /// <param name="canFastScan">Whether a drive ("C:\") has an index the helper can read; <see cref="CanFastScan"/> in the app.</param>
    public FastScanner(IndexHelperClient helper, Func<string, bool> canFastScan)
        : this(helper, canFastScan, new Win32DirectoryReader())
    {
    }

    internal FastScanner(IndexHelperClient helper, Func<string, bool> canFastScan, IDirectoryReader standardReader)
    {
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(canFastScan);
        ArgumentNullException.ThrowIfNull(standardReader);
        _helper = helper;
        _canFastScan = canFastScan;
        _standardReader = standardReader;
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
