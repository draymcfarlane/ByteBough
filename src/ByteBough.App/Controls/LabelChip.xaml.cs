using ByteBough.Core.Labels;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ByteBough.App.Controls;

/// <summary>
/// Shows a label as a small colored chip. <see cref="Kind"/> picks the colors, <see cref="Text"/> is the words.
/// These are dependency properties, so a list row that gets reused for another item (virtualization) recolors itself.
/// </summary>
public sealed partial class LabelChip : UserControl
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(LabelKind), typeof(LabelChip), new PropertyMetadata(LabelKind.Unknown, OnChanged));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(LabelChip), new PropertyMetadata("", OnChanged));

    // Background and text colors from docs/designs/html/3-explorer.html.
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) SystemColors = Pair(0x3A2224, 0xF4A3A6);
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) SafeColors = Pair(0x1D3533, 0x6EE0D3);
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) AppColors = Pair(0x1F2A40, 0x9CBBFF);
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) PlainColors = Pair(0x262A30, 0xC9CDD3);

    // The suggestion chips, from docs/designs/html/4-suggestions.html.
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) DuplicateColors = Pair(0x1F2A40, 0x9CBBFF);
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) VersionColors = Pair(0x2E2540, 0xCDB0FF);
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) OldDownloadColors = Pair(0x3A3020, 0xF5C77A);

    public LabelChip()
    {
        InitializeComponent();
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
        var (back, fore) = Kind switch
        {
            LabelKind.System or LabelKind.NotScanned => SystemColors,
            LabelKind.Cache or LabelKind.Temp => SafeColors,
            LabelKind.InstalledApps or LabelKind.AppOwned => AppColors,
            LabelKind.Duplicate => DuplicateColors,
            LabelKind.LikelyVersion => VersionColors,
            LabelKind.OldDownload => OldDownloadColors,
            _ => PlainColors,
        };
        Chip.Background = back;
        ChipText.Foreground = fore;
        ChipText.Text = Text;
        Chip.Visibility = string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static (SolidColorBrush, SolidColorBrush) Pair(int back, int fore) => (Brush(back), Brush(fore));

    private static SolidColorBrush Brush(int rgb) =>
        new(ColorHelper.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
}
