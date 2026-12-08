namespace ByteBough.Core.Suggestions;

/// <summary>Opens files for reading, for the duplicate search.</summary>
public interface IFileContents
{
    /// <summary>
    /// A seekable, read-only stream over the file. It must never download an online-only (OneDrive) file.
    /// Throws IOException or UnauthorizedAccessException when the file can't be read.
    /// </summary>
    Stream OpenRead(string path);
}
