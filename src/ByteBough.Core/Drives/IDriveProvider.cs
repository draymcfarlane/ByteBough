namespace ByteBough.Core.Drives;

/// <summary>Lists the drives ByteBough can scan: ready fixed and removable drives.</summary>
public interface IDriveProvider
{
    IReadOnlyList<DriveSummary> GetDrives();
}
