using ByteBough.Core.Formatting;
using ByteBough.Core.Scans;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>One row of Home's "Recent scans": path, when, "412 GB · 1.2M files" and an action.</summary>
public sealed partial class RecentScanViewModel(RecentScan scan, bool hasResults, Action<RecentScanViewModel> open)
{
    public RecentScan Scan => scan;

    public string Path => scan.Path;

    public string When => RelativeDate.Describe(scan.ScannedUtc.ToLocalTime(), DateTime.Now);

    /// <summary>The scan was cancelled before it read everything: "Partial scan".</summary>
    public bool IsPartial => scan.Partial;

    public string SizeAndFiles =>
        $"{ByteSize.Format(scan.SizeOnDisk)} · {CountFormat.Compact(scan.Files)} {(scan.Files == 1 ? "file" : "files")}";

    /// <summary>"Open results" when the results are in memory or saved; otherwise the folder is scanned again.</summary>
    public string ActionText => hasResults ? "Open results" : "Scan again";

    [RelayCommand]
    private void Open() => open(this);
}
