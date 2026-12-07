using ByteBough.Core.Drives;
using ByteBough.Core.Formatting;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;

namespace ByteBough.App.ViewModels;

/// <summary>One drive card on Home: "Windows", "NVMe SSD · system drive", the usage bar and "Scan C:".</summary>
public sealed partial class DriveCardViewModel(DriveSummary drive, Action<DriveCardViewModel> scan)
{
    public DriveSummary Drive => drive;

    public string Name => drive.Name;

    public string Letter => drive.Root.TrimEnd('\\');

    public string Description => drive.Description;

    public string UsedText => $"{ByteSize.Format(drive.UsedBytes)} used of {ByteSize.Format(drive.TotalBytes)}";

    public string FreeText => $"{ByteSize.Format(drive.FreeBytes)} free";

    public string ScanText => $"Scan {Letter}";

    public bool IsNearlyFull => DriveUsage.IsNearlyFull(drive.UsedBytes, drive.TotalBytes);

    // The bar is a two-column grid: used space, then free space, sized in proportion.
    public GridLength UsedWidth => new(UsedFraction, GridUnitType.Star);

    public GridLength FreeWidth => new(1 - UsedFraction, GridUnitType.Star);

    private double UsedFraction => drive.TotalBytes > 0 ? Math.Clamp((double)drive.UsedBytes / drive.TotalBytes, 0, 1) : 0;

    [RelayCommand]
    private void Scan() => scan(this);
}
