using System.Buffers.Binary;
using System.Runtime.InteropServices;
using ByteBough.Core.Scanning;
using Microsoft.Win32.SafeHandles;
using static ByteBough.Windows.Interop.NativeMethods;

namespace ByteBough.Windows.Scanning;

/// <summary>
/// Reads an NTFS drive's whole file index (its Master File Table) straight off the disk and writes it as a drive
/// index stream, for fast scan. Only admin can open a drive this way.
/// </summary>
/// <remarks>
/// The Master File Table holds one record per file and folder: names, parent folder, sizes, times. Reading it in
/// a few large sequential reads is quicker than asking Windows for each folder's listing, and it also covers
/// folders the standard scan isn't allowed to open.
/// </remarks>
public static class MftReader
{
    private const int VolumeDataBytes = 96; // NTFS_VOLUME_DATA_BUFFER

    /// <summary>
    /// Writes the header, every record and the end marker. Needs admin; without it, the header says AccessDenied.
    /// A drive that can't be read this way gets a NotSupported header. If reading stops part-way, the stream has no
    /// end marker, so the reader reports the index as cut short.
    /// </summary>
    public static DriveIndexStatus WriteTo(string volumeRoot, DriveIndexWriter writer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(volumeRoot);
        ArgumentNullException.ThrowIfNull(writer);
        ct.ThrowIfCancellationRequested();

        if (volumeRoot.Length != 3 || !char.IsAsciiLetter(volumeRoot[0]) || volumeRoot[1] != ':' || volumeRoot[2] != '\\')
        {
            return Refuse(writer, DriveIndexStatus.NotSupported, "Only a whole drive (such as C:\\) has a file index to read.");
        }

        try
        {
            var drive = new DriveInfo(volumeRoot);
            if (drive.DriveType == DriveType.NoRootDirectory)
            {
                return Refuse(writer, DriveIndexStatus.Failed, $"There's no drive {volumeRoot}.");
            }

            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
            {
                return Refuse(writer, DriveIndexStatus.NotSupported, $"{volumeRoot} is a {drive.DriveType} drive, which has no file index to read.");
            }

            if (!CanRead(drive.DriveFormat, drive.DriveType))
            {
                return Refuse(writer, DriveIndexStatus.NotSupported, $"{volumeRoot} uses {drive.DriveFormat}, not NTFS.");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Refuse(writer, DriveIndexStatus.Failed, e.Message);
        }

        using var volume = CreateFile($@"\\.\{volumeRoot[0]}:", GENERIC_READ, FILE_SHARE_READ_WRITE_DELETE, IntPtr.Zero,
            OPEN_EXISTING, FILE_FLAG_NO_BUFFERING | FILE_FLAG_SEQUENTIAL_SCAN, IntPtr.Zero);
        if (volume.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            return Refuse(writer, error == ERROR_ACCESS_DENIED ? DriveIndexStatus.AccessDenied : DriveIndexStatus.Failed,
                Marshal.GetPInvokeErrorMessage(error));
        }

        MftFileTable table;
        try
        {
            table = MftFileTable.Open(new VolumeReader(volume), ReadGeometry(volume));
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            return Refuse(writer, DriveIndexStatus.Failed, e.Message);
        }

        writer.WriteHeader(DriveIndexStatus.Ok, table.RootId, message: null);
        try
        {
            table.ReadAll(record => writer.Write(record), ct);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            return DriveIndexStatus.Failed; // no end marker: the reader sees the index cut short
        }

        writer.Finish();
        return DriveIndexStatus.Ok;
    }

    /// <summary>NTFS on a fixed or removable drive. FAT32, exFAT, ReFS, network and CD drives get the standard scan.</summary>
    public static bool CanRead(string fileSystemName, DriveType driveType) =>
        string.Equals(fileSystemName, "NTFS", StringComparison.OrdinalIgnoreCase) && driveType is DriveType.Fixed or DriveType.Removable;

    private static DriveIndexStatus Refuse(DriveIndexWriter writer, DriveIndexStatus status, string message)
    {
        writer.WriteHeader(status, rootId: 0, message);
        return status;
    }

    /// <exception cref="IOException">NTFS wouldn't say how the drive is laid out.</exception>
    private static unsafe NtfsGeometry ReadGeometry(SafeFileHandle volume)
    {
        var data = stackalloc byte[VolumeDataBytes];
        if (!DeviceIoControl(volume, FSCTL_GET_NTFS_VOLUME_DATA, null, 0, data, VolumeDataBytes, out _, IntPtr.Zero))
        {
            throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));
        }

        var span = new ReadOnlySpan<byte>(data, VolumeDataBytes);
        return new NtfsGeometry(
            BytesPerCluster: BinaryPrimitives.ReadInt32LittleEndian(span[44..]),
            BytesPerRecord: BinaryPrimitives.ReadInt32LittleEndian(span[48..]),
            MftStartLcn: BinaryPrimitives.ReadInt64LittleEndian(span[64..]),
            MftValidDataLength: BinaryPrimitives.ReadInt64LittleEndian(span[56..]));
    }

    /// <summary>Reads from the open drive at an exact position.</summary>
    private sealed class VolumeReader(SafeFileHandle volume) : IVolumeReader
    {
        public unsafe void Read(long offset, Span<byte> buffer)
        {
            fixed (byte* bytes = buffer)
            {
                var at = new NativeOverlapped { OffsetLow = unchecked((int)offset), OffsetHigh = (int)(offset >> 32) };
                if (!ReadFile(volume, bytes, (uint)buffer.Length, out var read, &at))
                {
                    throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));
                }

                if (read != buffer.Length)
                {
                    throw new IOException("The drive ended before its file index did.");
                }
            }
        }
    }
}
