using System.Runtime.InteropServices;
using ByteBough.Core.Drives;
using static ByteBough.Windows.Interop.NativeMethods;

namespace ByteBough.Windows.Drives;

/// <summary>Lists ready fixed and removable drives, with their size, free space and kind of storage.</summary>
public sealed class DriveProvider : IDriveProvider
{
    // STORAGE_BUS_TYPE values from winioctl.h.
    private const int BusTypeUsb = 7;
    private const int BusTypeSd = 12;
    private const int BusTypeMmc = 13;
    private const int BusTypeNvme = 17;

    public IReadOnlyList<DriveSummary> GetDrives()
    {
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
        var drives = new List<DriveSummary>();

        foreach (var drive in DriveInfo.GetDrives().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
            {
                continue; // network, CD/DVD and RAM drives aren't offered
            }

            try
            {
                if (!drive.IsReady)
                {
                    continue; // e.g. a card reader with no card in it
                }

                var root = drive.RootDirectory.FullName;
                var isSystemDrive = string.Equals(root, systemRoot, StringComparison.OrdinalIgnoreCase);
                var name = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                    ? drive.DriveType == DriveType.Removable ? "USB Drive" : "Local Disk"
                    : drive.VolumeLabel;

                var media = GetMedia(root);
                drives.Add(new DriveSummary(root, name, DriveDescription.Describe(media, isSystemDrive),
                    isSystemDrive, drive.TotalSize, drive.TotalFreeSpace, media));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The drive went away while we looked at it.
            }
        }

        return drives;
    }

    /// <summary>
    /// Asks the drive's storage device what it is. The device is opened with no read or write access
    /// (a query-only handle), which needs no admin rights. Null if Windows can't say.
    /// </summary>
    internal static DriveMedia? GetMedia(string root)
    {
        using var device = CreateFile(@"\\.\" + root.TrimEnd('\\'), 0, FILE_SHARE_READ_WRITE_DELETE,
            IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (device.IsInvalid)
        {
            return null;
        }

        switch (QueryBusType(device))
        {
            case BusTypeNvme:
                return DriveMedia.NvmeSsd;
            case BusTypeUsb:
                return DriveMedia.Usb;
            case BusTypeSd or BusTypeMmc:
                return DriveMedia.SdCard;
        }

        return QueryIncursSeekPenalty(device) switch
        {
            true => DriveMedia.Hdd,   // spinning disk: the head has to move
            false => DriveMedia.Ssd,
            null => null,
        };
    }

    private static unsafe int? QueryBusType(Microsoft.Win32.SafeHandles.SafeFileHandle device)
    {
        // STORAGE_DEVICE_DESCRIPTOR: BusType is the int at byte 28.
        const int BusTypeOffset = 28;
        var query = new StoragePropertyQuery { PropertyId = StorageDeviceProperty, QueryType = PropertyStandardQuery };
        var buffer = stackalloc byte[1024];
        return DeviceIoControl(device, IOCTL_STORAGE_QUERY_PROPERTY, &query, (uint)sizeof(StoragePropertyQuery),
                buffer, 1024, out var returned, IntPtr.Zero) && returned >= BusTypeOffset + sizeof(int)
            ? *(int*)(buffer + BusTypeOffset)
            : null;
    }

    private static unsafe bool? QueryIncursSeekPenalty(Microsoft.Win32.SafeHandles.SafeFileHandle device)
    {
        // DEVICE_SEEK_PENALTY_DESCRIPTOR: Version, Size, then a one-byte IncursSeekPenalty at byte 8.
        var query = new StoragePropertyQuery { PropertyId = StorageDeviceSeekPenaltyProperty, QueryType = PropertyStandardQuery };
        var buffer = stackalloc byte[12];
        return DeviceIoControl(device, IOCTL_STORAGE_QUERY_PROPERTY, &query, (uint)sizeof(StoragePropertyQuery),
                buffer, 12, out var returned, IntPtr.Zero) && returned >= 9
            ? buffer[8] != 0
            : null;
    }
}
