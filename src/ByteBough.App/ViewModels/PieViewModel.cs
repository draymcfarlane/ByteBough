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
    // The light theme uses deeper shades of the same hues, so the slices stand out on a light page.
    private static readonly string[] DarkSliceColors = ["#F5B95F", "#4FD1C5", "#7FA7F5", "#C9A0F5", "#F49AC1"];
    private static readonly string[] LightSliceColors = ["#E09B2D", "#2AA79A", "#4F7FE3", "#9A68DA", "#DC6A9E"];
    private const string DarkOtherColor = "#6B7280";
    private const string LightOtherColor = "#9AA1AB";
    private const double InnerRadius = 52;

    private IReadOnlyList<PieSlice> _slices = [];
    private ScanNode? _folder;
    private ScanNode? _root;
    private bool _dark = true;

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

    /// <summary>Redraws the donut in the dark or light colours (Explorer calls this when its theme changes).</summary>
    public void SetTheme(bool dark)
    {
        if (_dark == dark)
        {
            return;
        }

        _dark = dark;
        if (_folder is not null && _root is not null)
        {
            Show(_folder, _root);
        }
    }

    public void Show(ScanNode folder, ScanNode root)
    {
        _folder = folder;
        _root = root;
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
            var hex = slice.Node is null
                ? (_dark ? DarkOtherColor : LightOtherColor)
                : (_dark ? DarkSliceColors : LightSliceColors)[i];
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
