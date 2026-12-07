namespace ByteBough.Core.Scanning;

/// <summary>Starts scans. The standard scanner (Windows project) and, later, the fast MFT scanner implement this.</summary>
public interface IFileSystemScanner
{
    ScanSession Start(ScanRequest request, ILabeler labeler, CancellationToken cancellationToken);
}
