namespace ByteBough.Core.Scanning;

/// <summary>
/// Lists one folder. The Windows project implements this with Win32; tests use a fake drive.
/// Implementations must not throw for a single folder's problems: return <c>CouldNotRead</c> instead.
/// </summary>
public interface IDirectoryReader
{
    DirectoryListing Read(string folderPath);
}
