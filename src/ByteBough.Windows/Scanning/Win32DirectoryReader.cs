using System.Runtime.InteropServices;
using ByteBough.Core.Scanning;
using static ByteBough.Windows.Interop.NativeMethods;

namespace ByteBough.Windows.Scanning;

/// <summary>
/// Lists one folder with the Windows API. It opens only the folder itself, never the files inside it,
/// so a scan never changes a file's "last accessed" date and never trips over a file that's in use.
/// </summary>
/// <remarks>
/// <c>GetFileInformationByHandleEx(FileIdBothDirectoryInfo)</c> returns many entries per call, each with
/// its sizes, attributes, dates and file ID (used to spot hard links). File systems that don't support
/// it fall back to <c>FileFullDirectoryInfo</c>, which has no file IDs.
/// </remarks>
public sealed class Win32DirectoryReader : IDirectoryReader
{
    private const int BufferSize = 64 * 1024;

    // Byte offsets inside FILE_ID_BOTH_DIR_INFO / FILE_FULL_DIR_INFO (they share the first 68 bytes).
    private const int NextEntryOffset = 0;
    private const int LastAccessTimeOffset = 16;
    private const int LastWriteTimeOffset = 24;
    private const int EndOfFileOffset = 40;
    private const int AllocationSizeOffset = 48;
    private const int FileAttributesOffset = 56;
    private const int FileNameLengthOffset = 60;
    private const int EaSizeOffset = 64; // holds the reparse tag when the entry is a reparse point
    private const int FullInfoFileNameOffset = 68;
    private const int IdBothInfoFileIdOffset = 96;
    private const int IdBothInfoFileNameOffset = 104;

    private static readonly long MaxFileTime = DateTime.MaxValue.ToFileTimeUtc();

    public unsafe DirectoryListing Read(string folderPath)
    {
        using var handle = CreateFile(ToExtendedPath(folderPath), FILE_LIST_DIRECTORY, FILE_SHARE_READ_WRITE_DELETE,
            IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            // Access denied, missing, or not a folder: record it and let the scan carry on.
            return new DirectoryListing([], CouldNotRead: true);
        }

        var entries = new List<DirectoryEntry>();
        var infoClass = FileInfoByHandleClass.FileIdBothDirectoryInfo;
        var firstCall = true;

        // The directory structures contain 8-byte fields, so the buffer must be 8-byte aligned.
        var buffer = (byte*)NativeMemory.AlignedAlloc(BufferSize, 8);
        try
        {
            while (true)
            {
                if (!GetFileInformationByHandleEx(handle, infoClass, buffer, BufferSize))
                {
                    var error = Marshal.GetLastPInvokeError();
                    if (error == ERROR_NO_MORE_FILES || (firstCall && error == ERROR_FILE_NOT_FOUND))
                    {
                        break; // done (or an empty drive root, which has no "." entry)
                    }

                    if (firstCall && infoClass == FileInfoByHandleClass.FileIdBothDirectoryInfo && IsUnsupported(error))
                    {
                        infoClass = FileInfoByHandleClass.FileFullDirectoryInfo;
                        continue;
                    }

                    return new DirectoryListing(entries, CouldNotRead: true);
                }

                firstCall = false;
                AddEntries(buffer, infoClass == FileInfoByHandleClass.FileIdBothDirectoryInfo, entries);
            }
        }
        finally
        {
            NativeMemory.AlignedFree(buffer);
        }

        return new DirectoryListing(entries, CouldNotRead: false);
    }

    /// <summary>
    /// Adds the \\?\ prefix, which lifts the 260-character limit and stops Windows from "tidying" names
    /// (it would otherwise drop a trailing dot or space and open the wrong item).
    /// </summary>
    internal static string ToExtendedPath(string path)
    {
        path = path.Replace('/', '\\');
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return path;
        }

        if (!Path.IsPathFullyQualified(path))
        {
            path = Path.GetFullPath(path);
        }

        return path.StartsWith(@"\\", StringComparison.Ordinal)
            ? @"\\?\UNC\" + path[2..]   // network share: \\server\share → \\?\UNC\server\share
            : @"\\?\" + path;
    }

    private static bool IsUnsupported(int error) =>
        error is ERROR_INVALID_PARAMETER or ERROR_NOT_SUPPORTED or ERROR_INVALID_LEVEL or ERROR_INVALID_FUNCTION;

    private static unsafe void AddEntries(byte* buffer, bool hasFileIds, List<DirectoryEntry> entries)
    {
        var entry = buffer;
        while (true)
        {
            var nameLength = (int)(*(uint*)(entry + FileNameLengthOffset) / sizeof(char));
            var name = new ReadOnlySpan<char>(entry + (hasFileIds ? IdBothInfoFileNameOffset : FullInfoFileNameOffset), nameLength);

            if (!name.SequenceEqual(".") && !name.SequenceEqual(".."))
            {
                var attributes = (FileAttributes)(*(uint*)(entry + FileAttributesOffset));
                var isFolder = attributes.HasFlag(FileAttributes.Directory);
                var reparseTag = attributes.HasFlag(FileAttributes.ReparsePoint) ? *(uint*)(entry + EaSizeOffset) : 0;

                entries.Add(new DirectoryEntry(
                    new string(name),
                    isFolder,
                    LogicalSize: isFolder ? 0 : *(long*)(entry + EndOfFileOffset),
                    AllocatedSize: isFolder ? 0 : *(long*)(entry + AllocationSizeOffset),
                    attributes,
                    reparseTag,
                    LastWriteUtc: FromFileTime(*(long*)(entry + LastWriteTimeOffset)),
                    LastAccessUtc: FromFileTime(*(long*)(entry + LastAccessTimeOffset)),
                    FileId: hasFileIds ? *(ulong*)(entry + IdBothInfoFileIdOffset) : 0));
            }

            var next = *(uint*)(entry + NextEntryOffset);
            if (next == 0)
            {
                return;
            }

            entry += next;
        }
    }

    /// <summary>A FILETIME as UTC; zero, negative or impossible times become <see cref="DateTime.MinValue"/>.</summary>
    internal static DateTime FromFileTime(long fileTime) =>
        fileTime <= 0 || fileTime > MaxFileTime ? DateTime.MinValue : DateTime.FromFileTimeUtc(fileTime);
}
