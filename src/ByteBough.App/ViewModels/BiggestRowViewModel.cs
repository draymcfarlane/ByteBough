using ByteBough.Core.Formatting;
using ByteBough.Core.Scanning;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ByteBough.App.ViewModels;

/// <summary>One row of "Biggest so far". Rows are updated in place on every tick, so the list doesn't flicker.</summary>
public sealed partial class BiggestRowViewModel : ObservableObject
{
    /// <summary>Width of a full bar, in pixels (the design's 160).</summary>
    public const double BarMaxWidth = 160;

    [ObservableProperty]
    public partial string Path { get; set; } = "";

    [ObservableProperty]
    public partial string SizeText { get; set; } = "";

    [ObservableProperty]
    public partial double BarWidth { get; set; }

    /// <summary>Shows <paramref name="node"/>, with its bar measured against the biggest row's size.</summary>
    public void Show(ScanNode node, long biggestSize)
    {
        long size = node.SizeOnDisk;
        Path = node.FullPath;
        SizeText = ByteSize.Format(size);
        BarWidth = biggestSize > 0 ? Math.Round(BarMaxWidth * size / biggestSize) : 0;
    }
}
