using ByteBough.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.Services;

/// <summary>
/// Applies the Theme setting. System follows Windows' light or dark mode, including when Windows switches;
/// Dark and Light stay put. It sets RequestedTheme on the window's content, so every page switches at once,
/// without a restart. Anything that reads the theme follows the content's ActualTheme and ActualThemeChanged.
/// </summary>
public sealed class ThemeService(SettingsService settings)
{
    private FrameworkElement? _root;

    /// <summary>Called once by the main window, before it's shown, with its content.</summary>
    public void Attach(FrameworkElement root)
    {
        _root = root;
        Apply(settings.Current.Theme);
    }

    public void Apply(ThemeChoice choice)
    {
        if (_root is not null)
        {
            _root.RequestedTheme = choice switch
            {
                ThemeChoice.Dark => ElementTheme.Dark,
                ThemeChoice.Light => ElementTheme.Light,
                _ => ElementTheme.Default, // the app's theme, which is Windows'
            };
        }
    }

    /// <summary>
    /// A ContentDialog opens in a layer above the window's content, so it doesn't inherit the content's theme.
    /// Call this after setting its XamlRoot, before ShowAsync, to give it the window's theme.
    /// </summary>
    public static void Match(ContentDialog dialog)
    {
        if (dialog.XamlRoot?.Content is FrameworkElement root)
        {
            dialog.RequestedTheme = root.ActualTheme;
        }
    }
}
