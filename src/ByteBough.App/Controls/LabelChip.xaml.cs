using ByteBough.Core.Labels;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ByteBough.App.Controls;

/// <summary>
/// Shows a label as a small colored chip. <see cref="Kind"/> picks the colors, <see cref="Text"/> is the words.
/// These are dependency properties, so a list row that gets reused for another item (virtualization) recolors itself.
/// The colors come from <see cref="LabelPalette"/> for the chip's actual theme, and change when the theme does.
/// </summary>
public sealed partial class LabelChip : UserControl
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(LabelKind), typeof(LabelChip), new PropertyMetadata(LabelKind.Unknown, OnChanged));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(LabelChip), new PropertyMetadata("", OnChanged));

    // One brush per colour, shared by every chip (all on the UI thread).
    private static readonly Dictionary<uint, SolidColorBrush> Brushes = [];

    public LabelChip()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => Update();
        Update();
    }

    public LabelKind Kind
    {
        get => (LabelKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((LabelChip)d).Update();

    private void Update()
    {
        var colors = LabelPalette.For(Kind, dark: ActualTheme != ElementTheme.Light);
        Chip.Background = Brush(colors.Back);
        ChipText.Foreground = Brush(colors.Fore);
        ChipText.Text = Text;
        Chip.Visibility = string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static SolidColorBrush Brush(uint rgb)
    {
        if (!Brushes.TryGetValue(rgb, out var brush))
        {
            brush = new SolidColorBrush(ColorHelper.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            Brushes[rgb] = brush;
        }

        return brush;
    }
}
