using System.Collections.ObjectModel;
using ByteBough.Core.Explorer;
using ByteBough.Core.Formatting;
using ByteBough.Core.Scanning;
using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.UI.Xaml.Media;
using SkiaSharp;

namespace ByteBough.App.ViewModels;

/// <summary>One line of the donut's legend.</summary>
public sealed record LegendItem(string Name, string SizeText, SolidColorBrush Color);

/// <summary>The donut: what the focused folder is made of, biggest parts first.</summary>
public sealed partial class PieViewModel : ObservableObject
{
    // Design colors: amber, teal, blue, purple, then grey for "Other". A fifth real slice (no "Other") gets rose.
    private static readonly string[] SliceColors = ["#F5B95F", "#4FD1C5", "#7FA7F5", "#C9A0F5", "#F49AC1"];
    private const string OtherColor = "#6B7280";
    private const double InnerRadius = 52;

    private IReadOnlyList<PieSlice> _slices = [];

    [ObservableProperty]
    public partial ISeries[] Series { get; set; } = [];

    [ObservableProperty]
    public partial string CenterSize { get; set; } = "";

    /// <summary>The folder's path from the scan root, e.g. "Users\you" (the root shows its own path).</summary>
    [ObservableProperty]
    public partial string CenterPath { get; set; } = "";

    [ObservableProperty]
    public partial bool HasSlices { get; set; }

    public ObservableCollection<LegendItem> Legend { get; } = [];

    public void Show(ScanNode folder, ScanNode root)
    {
        CenterSize = ByteSize.Format(folder.SizeOnDisk);
        CenterPath = ReferenceEquals(folder, root)
            ? root.FullPath
            : folder.FullPath[root.FullPath.Length..].TrimStart('\\');

        _slices = PieSlices.For(folder);
        HasSlices = _slices.Count > 0;

        var series = new ISeries[_slices.Count];
        Legend.Clear();
        for (int i = 0; i < _slices.Count; i++)
        {
            var slice = _slices[i];
            var hex = slice.Node is null ? OtherColor : SliceColors[i];
            var sizeText = ByteSize.Format(slice.Size);
            series[i] = new PieSeries<double>
            {
                Name = slice.Name,
                Values = [slice.Size],
                InnerRadius = InnerRadius,
                Fill = new SolidColorPaint(SKColor.Parse(hex)),
                Stroke = null,
                ToolTipLabelFormatter = _ => sizeText,
            };
            Legend.Add(new LegendItem(slice.Name, sizeText, new SolidColorBrush(ToColor(hex))));
        }

        Series = series;
    }

    /// <summary>The slice a clicked series stands for, or null.</summary>
    public PieSlice? SliceFor(ISeries? series)
    {
        int index = series is null ? -1 : Array.IndexOf(Series, series);
        return index >= 0 && index < _slices.Count ? _slices[index] : null;
    }

    private static global::Windows.UI.Color ToColor(string hex)
    {
        var c = SKColor.Parse(hex);
        return global::Windows.UI.Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue);
    }
}
