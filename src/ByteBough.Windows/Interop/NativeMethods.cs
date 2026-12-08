using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ByteBough.Windows.Interop;

/// <summary>
/// Windows API calls. [LibraryImport] generates the marshalling code at build time
/// (the modern, faster replacement for [DllImport]).
/// </summary>
internal static partial class NativeMethods
{
    internal const uint FILE_LIST_DIRECTORY = 0x0001;
    internal const uint FILE_SHARE_READ_WRITE_DELETE = 0x0001 | 0x0002 | 0x0004;
    internal const uint OPEN_EXISTING = 3;

    /// <summary>Needed to open a folder (not a file) with CreateFile.</summary>
    internal const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

    internal const int ERROR_INVALID_FUNCTION = 1;
    internal const int ERROR_FILE_NOT_FOUND = 2;
    internal const int ERROR_NO_MORE_FILES = 18;
    internal const int ERROR_NOT_SUPPORTED = 50;
    internal const int ERROR_INVALID_PARAMETER = 87;
    internal const int ERROR_INVALID_LEVEL = 124;

    internal enum FileInfoByHandleClass
    {
        FileIdBothDirectoryInfo = 10,
        FileFullDirectoryInfo = 14,
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool GetFileInformationByHandleEx(SafeFileHandle file,
        FileInfoByHandleClass fileInformationClass, void* fileInformation, uint bufferSize);

    internal const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    internal const int StorageDeviceProperty = 0;
    internal const int StorageDeviceSeekPenaltyProperty = 7;
    internal const int PropertyStandardQuery = 0;

    [StructLayout(LayoutKind.Sequential)]
    internal struct StoragePropertyQuery
    {
        public int PropertyId;
        public int QueryType;
        public byte AdditionalParameters;
    }

    // --- Fast scan: reading a drive's Master File Table straight off the disk (admin only) ---

    internal const uint GENERIC_READ = 0x80000000;
    internal const int ERROR_ACCESS_DENIED = 5;

    /// <summary>Reads go straight to the disk, skipping Windows' cache: faster for one big read, and the cache isn't flooded.</summary>
    internal const uint FILE_FLAG_NO_BUFFERING = 0x20000000;
    internal const uint FILE_FLAG_SEQUENTIAL_SCAN = 0x08000000;

    /// <summary>Asks NTFS for its layout: cluster and record sizes, and where the Master File Table starts.</summary>
    internal const uint FSCTL_GET_NTFS_VOLUME_DATA = 0x00090064;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool ReadFile(SafeFileHandle file, byte* buffer, uint bytesToRead, out uint bytesRead,
        NativeOverlapped* overlapped);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool DeviceIoControl(SafeFileHandle device, uint ioControlCode,
        void* inBuffer, uint inBufferSize, void* outBuffer, uint outBufferSize, out uint bytesReturned, IntPtr overlapped);

    /// <summary>Asks Windows where a known folder (Downloads, AppData...) really is, even if the user moved it.</summary>
    [LibraryImport("shell32.dll")]
    internal static unsafe partial int SHGetKnownFolderPath(Guid* folderId, uint flags, IntPtr token, out IntPtr path);

    // --- Clean-up: volumes, and the Windows shell's file operations ---

    internal const uint CLSCTX_ALL = 0x17;

    /// <summary>Makes a COM object: here the shell's FileOperation, what File Explorer uses to delete things.</summary>
    [LibraryImport("ole32.dll")]
    internal static partial int CoCreateInstance(in Guid classId, IntPtr outer, uint context, in Guid interfaceId,
        out IFileOperation? operation);

    /// <summary>A shell item for a path, which IFileOperation works on.</summary>
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int SHCreateItemFromParsingName(string path, IntPtr bindContext, in Guid interfaceId,
        out IShellItem? item);

    /// <summary>The mount point a path lives on: "C:\" for C:\Users\you.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumePathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool GetVolumePathName(string fileName, char* volumePathName, uint bufferLength);

    /// <summary>The volume behind a mount point, "\\?\Volume{guid}\". Fails for subst and network drives.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeNameForVolumeMountPointW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool GetVolumeNameForVolumeMountPoint(string mountPoint, char* volumeName, uint bufferLength);

    [LibraryImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetDiskFreeSpaceEx(string directory, out ulong freeBytesForUser, out ulong totalBytes, out ulong totalFreeBytes);

    /// <summary>The process on the other end of a named pipe ByteBough made (fast scan checks it's the helper it started).</summary>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);

    /// <summary>Spells out 8.3 short names ("C:\PROGRA~1" → "C:\Program Files"). Returns the length, or 0 on failure.</summary>
    [LibraryImport("kernel32.dll", EntryPoint = "GetLongPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static unsafe partial uint GetLongPathName(string shortPath, char* longPath, uint bufferLength);

    internal const uint SEE_MASK_NOCLOSEPROCESS = 0x00000040; // hand back the started process
    internal const uint SEE_MASK_NOASYNC = 0x00000100;        // finish before returning (we're on a background thread)
    internal const uint SEE_MASK_FLAG_NO_UI = 0x00000400;     // no error boxes of Windows' own
    internal const int SW_HIDE = 0;

    /// <summary>SHELLEXECUTEINFOW. Strings are pointers the caller pins for the call.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ShellExecuteInfo
    {
        public int Size;
        public uint Mask;
        public IntPtr Window;
        public IntPtr Verb;
        public IntPtr File;
        public IntPtr Parameters;
        public IntPtr Directory;
        public int Show;
        public IntPtr InstApp;
        public IntPtr IdList;
        public IntPtr Class;
        public IntPtr ClassKey;
        public uint HotKey;
        public IntPtr IconOrMonitor;
        public IntPtr Process;
    }

    /// <summary>Runs a program the way Explorer would; with the "runas" verb, Windows asks for admin first.</summary>
    [LibraryImport("shell32.dll", EntryPoint = "ShellExecuteExW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ShellExecuteEx(ref ShellExecuteInfo info);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    internal static partial int GetProcessId(SafeProcessHandle process);
}
