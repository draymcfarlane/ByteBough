using ByteBough.App.ViewModels;
using Microsoft.UI.Xaml;

namespace ByteBough.App.Views;

/// <summary>
/// Looks for the clean-up screens, used from x:Bind inside list templates. Each returns a style from
/// Styles/Theme.xaml rather than a brush: a style's {ThemeResource} setters follow the theme of the element
/// they're on, and switch with it, where a brush looked up here would be stuck in the app's theme.
/// </summary>
public static class CleanupLook
{
    /// <summary>A size is amber and bold when its item has a problem (design 5).</summary>
    public static Style SizeStyle(bool hasProblem) => Get(hasProblem ? "ReviewProblemSizeTextStyle" : "ReviewSizeTextStyle");

    /// <summary>The Result page's chip (design 6): green for done, amber for skipped, red for failed.</summary>
    public static Style ChipStyle(OutcomeTone tone) => Get(Prefix(tone) + "ChipStyle");

    public static Style ChipTextStyle(OutcomeTone tone) => Get(Prefix(tone) + "ChipTextStyle");

    public static bool Not(bool value) => !value;

    private static string Prefix(OutcomeTone tone) => tone switch
    {
        OutcomeTone.Good => "Good",
        OutcomeTone.Bad => "Bad",
        _ => "Warning",
    };

    private static Style Get(string key) => (Style)Application.Current.Resources[key];
}
