using System.ComponentModel;
using System.Runtime.InteropServices;
using ByteBough.Core.Suggestions;
using ByteBough.Windows.Scanning;
using static ByteBough.Windows.Interop.NativeMethods;

namespace ByteBough.Windows.Files;

/// <summary>
/// Opens files for the duplicate search without ever downloading a OneDrive online-only file:
/// FILE_FLAG_OPEN_NO_RECALL tells Windows to leave the data in the cloud. Other programs can keep
/// reading, writing or deleting the file while it's open.
/// </summary>
public sealed class NoRecallFileContents : IFileContents
{
    private const uint GENERIC_READ = 0x80000000;
    private const uint FILE_FLAG_OPEN_NO_RECALL = 0x00100000;
    private const uint FILE_FLAG_SEQUENTIAL_SCAN = 0x08000000;

    public Stream OpenRead(string path)
    {
        var handle = CreateFile(Win32DirectoryReader.ToExtendedPath(path), GENERIC_READ, FILE_SHARE_READ_WRITE_DELETE,
            IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OPEN_NO_RECALL | FILE_FLAG_SEQUENTIAL_SCAN, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new IOException($"Couldn't open {path}: {new Win32Exception(error).Message}", unchecked((int)0x80070000 | error));
        }

        // No FileStream buffer: the finder reads in large blocks itself.
        return new FileStream(handle, FileAccess.Read, bufferSize: 0);
    }
}
