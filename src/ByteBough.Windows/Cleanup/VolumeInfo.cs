using System.ComponentModel;
using ByteBough.Windows.Interop;
using Microsoft.Win32;

namespace ByteBough.Windows.Cleanup;

/// <summary>Reads volume facts from Windows: volume IDs, free space, drive types and the Recycle Bin's settings.</summary>
public sealed class VolumeInfo : IVolumeInfo
{
    private const string BitBucketKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\";
    private const int MaxPath = 1024;

    public unsafe string? VolumeId(string path)
    {
        if (IsUnc(path))
        {
            return null;
        }

        var mountPoint = stackalloc char[MaxPath];
        if (!NativeMethods.GetVolumePathName(path, mountPoint, MaxPath))
        {
            return null;
        }

        var volume = stackalloc char[MaxPath];
        if (!NativeMethods.GetVolumeNameForVolumeMountPoint(new string(mountPoint), volume, MaxPath))
        {
            return null;
        }

        // "\\?\Volume{0b5c...}\" → "{0b5c...}"
        var name = new string(volume);
        var start = name.IndexOf('{');
        var end = name.IndexOf('}');
        return start >= 0 && end > start ? name[start..(end + 1)] : null;
    }

    public long FreeBytes(string folder)
    {
        if (!NativeMethods.GetDiskFreeSpaceEx(folder, out var free, out _, out _))
        {
            throw new IOException($"Couldn't read the free space for {folder}.", new Win32Exception());
        }

        return free > long.MaxValue ? long.MaxValue : (long)free;
    }

    public bool IsNetwork(string path) => IsUnc(path) || DriveTypeOf(path) == DriveType.Network;

    public bool IsRemovable(string path) => DriveTypeOf(path) is DriveType.Removable or DriveType.CDRom;

    public RecycleBinLimits? RecycleBin(string volumeId)
    {
        using var key = Registry.CurrentUser.OpenSubKey(BitBucketKey + volumeId);
        if (key is null)
        {
            return null;
        }

        var nuke = key.GetValue("NukeOnDelete") is int n && n != 0;
        long? max = key.GetValue("MaxCapacity") is int mb ? (uint)mb * 1_048_576L : null;
        return new RecycleBinLimits(nuke, max);
    }

    /// <summary>"\\server\share\…" (not the "\\?\" and "\\.\" forms of local paths).</summary>
    private static bool IsUnc(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal)
        && !path.StartsWith(@"\\?\", StringComparison.Ordinal)
        && !path.StartsWith(@"\\.\", StringComparison.Ordinal);

    private static DriveType DriveTypeOf(string path)
    {
        try
        {
            var root = Path.GetPathRoot(path);
            return string.IsNullOrEmpty(root) ? DriveType.Unknown : new DriveInfo(root).DriveType;
        }
        catch (Exception e) when (e is ArgumentException or IOException)
        {
            return DriveType.Unknown;
        }
    }
}
