namespace ByteBough.Windows.Cleanup;

/// <summary>A drive's Recycle Bin settings (Recycle Bin → Properties). Null capacity means no limit is set.</summary>
public sealed record RecycleBinLimits(bool NukeOnDelete, long? MaxCapacityBytes);

/// <summary>What the clean-up pre-checks need to know about the drive a path is on.</summary>
public interface IVolumeInfo
{
    /// <summary>The volume's "{guid}", or null when Windows has no volume for it (network and subst drives).</summary>
    string? VolumeId(string path);

    /// <summary>Free space you can use on the folder's drive.</summary>
    long FreeBytes(string folder);

    bool IsNetwork(string path);

    /// <summary>True for removable drives and CD/DVD drives, which have no Recycle Bin.</summary>
    bool IsRemovable(string path);

    /// <summary>The volume's Recycle Bin settings, or null when Windows hasn't stored any.</summary>
    RecycleBinLimits? RecycleBin(string volumeId);
}
