using ByteBough.App.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.Text;

namespace ByteBough.App.Views;

/// <summary>Colors for the clean-up screens, used from x:Bind inside list templates.</summary>
public static class CleanupLook
{
    // Chip colors from docs/designs/html/6-cleanup-result.html: green for done, amber for skipped, red for failed.
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) Good = Pair(0x23302A, 0x7FE0A3);
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) Warning = Pair(0x3A3020, 0xF5C77A);
    private static readonly (SolidColorBrush Back, SolidColorBrush Fore) Bad = Pair(0x3A2224, 0xF4A3A6);

    /// <summary>A size is amber and bold when its item has a problem (design 5).</summary>
    public static Brush SizeBrush(bool hasProblem) => hasProblem
        ? (Brush)Application.Current.Resources["WarningAmberBrush"]
        : (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];

    public static FontWeight SizeWeight(bool hasProblem) => hasProblem ? FontWeights.SemiBold : FontWeights.Normal;

    public static Brush ChipBack(OutcomeTone tone) => Colors(tone).Back;

    public static Brush ChipFore(OutcomeTone tone) => Colors(tone).Fore;

    public static bool Not(bool value) => !value;

    private static (SolidColorBrush Back, SolidColorBrush Fore) Colors(OutcomeTone tone) => tone switch
    {
        OutcomeTone.Good => Good,
        OutcomeTone.Bad => Bad,
        _ => Warning,
    };

    private static (SolidColorBrush, SolidColorBrush) Pair(uint back, uint fore) => (Brush(back), Brush(fore));

    private static SolidColorBrush Brush(uint rgb) =>
        new(ColorHelper.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
}
