namespace ByteBough.Core.Drives;

/// <summary>What kind of storage a drive is on, as far as Windows can tell.</summary>
public enum DriveMedia
{
    Hdd,
    Ssd,
    NvmeSsd,
    Usb,
    SdCard,
}

public static class DriveDescription
{
    /// <summary>"NVMe SSD · system drive", "SSD", "HDD". The media part is left out when it's unknown.</summary>
    public static string Describe(DriveMedia? media, bool isSystemDrive)
    {
        var mediaText = media switch
        {
            DriveMedia.NvmeSsd => "NVMe SSD",
            DriveMedia.Ssd => "SSD",
            DriveMedia.Hdd => "HDD",
            DriveMedia.Usb => "USB drive",
            DriveMedia.SdCard => "SD card",
            _ => null,
        };

        if (isSystemDrive)
        {
            return mediaText is null ? "System drive" : mediaText + " · system drive";
        }

        return mediaText ?? "";
    }
}
