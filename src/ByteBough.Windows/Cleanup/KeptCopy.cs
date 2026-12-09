using ByteBough.Core.Scanning;

namespace ByteBough.Windows.Cleanup;

/// <summary>
/// The copy a duplicate row keeps, checked again just before its other copies go (after the second confirmation).
/// If it's gone, or its length or last-write date changed since the scan, it may no longer match them, so they stay.
/// </summary>
internal static class KeptCopy
{
    public static bool Changed(ScanNode keep)
    {
        try
        {
            var file = new FileInfo(keep.FullPath);
            return !file.Exists || file.Length != keep.LogicalSize || file.LastWriteTimeUtc != keep.LastWriteUtc;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return true; // can't tell, so the copies stay
        }
    }
}
