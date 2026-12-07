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

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool DeviceIoControl(SafeFileHandle device, uint ioControlCode,
        void* inBuffer, uint inBufferSize, void* outBuffer, uint outBufferSize, out uint bytesReturned, IntPtr overlapped);

    /// <summary>Asks Windows where a known folder (Downloads, AppData...) really is, even if the user moved it.</summary>
    [LibraryImport("shell32.dll")]
    internal static unsafe partial int SHGetKnownFolderPath(Guid* folderId, uint flags, IntPtr token, out IntPtr path);
}
