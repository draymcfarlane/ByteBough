using ByteBough.Core.Scanning;

namespace ByteBough.Windows.Scanning;

/// <summary>
/// The default scan: lists folders with ordinary Windows calls, so it needs no admin rights.
/// Folders Windows won't let it open are marked "couldn't read" and the scan carries on.
/// </summary>
public sealed class StandardScanner : IFileSystemScanner
{
    private readonly Win32DirectoryReader _reader = new();

    /// <remarks>Uses <see cref="ScanRequest.MaxParallelism"/> as given (the app picks 2 for spinning disks).</remarks>
    public ScanSession Start(ScanRequest request, ILabeler labeler, CancellationToken cancellationToken) =>
        new DirectoryWalker(_reader, labeler).Start(request, cancellationToken);
}
