using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using SkiaSharp;

namespace ByteBough.App.Views;

public sealed partial class ExplorerPage : Page
{
    // Sample slices from docs/designs/png/3-explorer.png (GB).
    private static readonly (string Name, double Gb, string Hex)[] Sample =
    [
        ("Downloads", 71, "#F5B95F"),
        ("AppData", 22, "#4FD1C5"),
        ("Documents", 14, "#7FA7F5"),
        ("Videos", 11, "#C9A0F5"),
        ("Other", 8, "#6B7280"),
    ];

    public ExplorerPage()
    {
        InitializeComponent();

        Donut.Series = Sample.Select(s => (ISeries)new PieSeries<double>
        {
            Name = s.Name,
            Values = [s.Gb],
            InnerRadius = 58,
            Fill = new SolidColorPaint(SKColor.Parse(s.Hex)),
            Stroke = null,
        }).ToArray();

        foreach (var s in Sample)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(new Rectangle { Width = 10, Height = 10, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(ToColor(s.Hex)), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = s.Name, Width = 110 });
            row.Children.Add(new TextBlock { Text = $"{s.Gb:0} GB", Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"] });
            Legend.Items.Add(row);
        }
    }

    private static global::Windows.UI.Color ToColor(string hex)
    {
        var c = SKColor.Parse(hex);
        return global::Windows.UI.Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue);
    }
}
