using System.Runtime.InteropServices;

namespace ByteBough.Windows.Tests;

/// <summary>
/// A fresh, empty folder under %TEMP%\ByteBough.Tests, deleted again on Dispose. Windows tests only
/// ever create and read files inside one of these, never the owner's real files.
/// </summary>
public sealed partial class TempFolder : IDisposable
{
    private static readonly string BaseFolder = LongPath(Path.Combine(Path.GetTempPath(), "ByteBough.Tests"));
    private readonly List<string> _junctions = [];

    public TempFolder()
    {
        Root = Path.Combine(BaseFolder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    /// <summary>The folder's full path, without a trailing backslash.</summary>
    public string Root { get; }

    public string PathOf(string relativePath) => Path.Combine(Root, relativePath);

    /// <summary>Creates a file of <paramref name="size"/> bytes (and any folders above it). Returns its full path.</summary>
    public string File(string relativePath, int size = 0)
    {
        var path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    public string Folder(string relativePath) => Directory.CreateDirectory(PathOf(relativePath)).FullName;

    /// <summary>Creates an NTFS-compressed file of <paramref name="size"/> bytes of repeating text, so it takes less room than its size.</summary>
    public unsafe string Compressed(string relativePath, int size)
    {
        var path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite))
        {
            ushort format = 1; // COMPRESSION_FORMAT_DEFAULT
            if (!DeviceIoControl(stream.SafeFileHandle, 0x0009C040 /* FSCTL_SET_COMPRESSION */, &format, sizeof(ushort),
                    null, 0, out _, IntPtr.Zero))
            {
                throw new IOException($"FSCTL_SET_COMPRESSION failed: {Marshal.GetLastPInvokeErrorMessage()}");
            }

            var text = new byte[size];
            for (var i = 0; i < size; i++)
            {
                text[i] = (byte)('a' + (i % 26));
            }

            stream.Write(text);
        }

        return path;
    }

    /// <summary>Creates a second name for an existing file (a hard link). Both names share one file ID.</summary>
    public string HardLink(string relativePath, string existingRelativePath)
    {
        var path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!CreateHardLink(path, PathOf(existingRelativePath), IntPtr.Zero))
        {
            throw new IOException($"CreateHardLink failed: {Marshal.GetLastPInvokeErrorMessage()}");
        }

        return path;
    }

    /// <summary>
    /// Creates a file that Windows has compacted (<c>compact /exe</c>, as CompactOS does): its data moves into a hidden
    /// compressed stream. On disk the file is a reparse point, but Windows' overlay filter hides that from programs,
    /// which see an ordinary file that takes less room. Needs no admin rights.
    /// </summary>
    public string Compacted(string relativePath, int size)
    {
        var path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var text = new byte[size];
        for (var i = 0; i < size; i++)
        {
            text[i] = (byte)('a' + (i % 26));
        }

        System.IO.File.WriteAllBytes(path, text);
        using var compact = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "compact.exe", $"/c /exe:xpress4k \"{path}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!;
        compact.StandardOutput.ReadToEnd();
        compact.WaitForExit();
        if (compact.ExitCode != 0)
        {
            throw new IOException($"compact /exe failed with exit code {compact.ExitCode}");
        }

        return path;
    }

    /// <summary>Creates a junction (a folder that points at another folder). Needs no admin rights.</summary>
    public string Junction(string relativePath, string targetRelativePath)
    {
        var path = PathOf(relativePath);
        using var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "cmd.exe", $"/c mklink /J \"{path}\" \"{PathOf(targetRelativePath)}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!;
        mklink.StandardOutput.ReadToEnd();
        mklink.WaitForExit();
        if (mklink.ExitCode != 0 || !Directory.Exists(path))
        {
            throw new IOException($"mklink /J failed with exit code {mklink.ExitCode}");
        }

        _junctions.Add(path);
        return path;
    }

    public void Dispose()
    {
        // Guard: only ever delete a folder this class created.
        if (!Root.StartsWith(BaseFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Refusing to delete {Root}");
        }

        try
        {
            // Remove junctions first, on their own: deleting one removes only the link, never what it
            // points at, and the recursive delete below then never meets a link.
            foreach (var junction in _junctions)
            {
                Directory.Delete(@"\\?\" + junction, recursive: false);
            }

            // The \\?\ prefix lets Windows delete names like "trailing dot." exactly as written.
            Directory.Delete(@"\\?\" + Root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Leftover temp files are harmless; don't hide the test's own result.
        }
    }

    /// <summary>
    /// Expands 8.3 short names (GitHub's runner has TEMP = C:\Users\RUNNER~1\...). The drive index holds long names
    /// only, so a test comparing it with a folder needs that folder's long path.
    /// </summary>
    private static unsafe string LongPath(string path)
    {
        Directory.CreateDirectory(path);
        var buffer = stackalloc char[32_768];
        var length = GetLongPathName(path, buffer, 32_768);
        return length is 0 or > 32_768 ? path : new string(buffer, 0, (int)length);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetLongPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint GetLongPathName(string shortPath, char* longPath, uint bufferLength);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint ioControlCode,
        void* inBuffer, uint inBufferSize, void* outBuffer, uint outBufferSize, out uint bytesReturned, IntPtr overlapped);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateHardLink(string newFileName, string existingFileName, IntPtr securityAttributes);
}
