using System.Runtime.InteropServices;

namespace ByteBough.Windows.Tests;

/// <summary>
/// A fresh, empty folder under %TEMP%\ByteBough.Tests, deleted again on Dispose. Windows tests only
/// ever create and read files inside one of these, never the owner's real files.
/// </summary>
public sealed partial class TempFolder : IDisposable
{
    private static readonly string BaseFolder = Path.Combine(Path.GetTempPath(), "ByteBough.Tests");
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

    [LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateHardLink(string newFileName, string existingFileName, IntPtr securityAttributes);
}
