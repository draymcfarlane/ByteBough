using ByteBough.App.Views;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.Services;

/// <summary>Names of the app's screens.</summary>
public static class PageKeys
{
    public const string Home = "Home";
    public const string Scanning = "Scanning";
    public const string Explorer = "Explorer";
    public const string Suggestions = "Suggestions";
    public const string History = "History";
    public const string Settings = "Settings";
    public const string CleanupResult = "CleanupResult";
    public const string FirstRun = "FirstRun";
}

/// <summary>
/// Moves between screens. View models ask for a screen by name; this keeps the left menu's highlight
/// in step, so a view model never touches a Frame or the NavigationView itself.
/// </summary>
public sealed class NavigationService
{
    private Frame? _frame;
    private NavigationView? _menu;

    /// <summary>True while this class changes the menu's selection itself (so the window doesn't navigate twice).</summary>
    public bool IsUpdatingMenu { get; private set; }

    public void Attach(Frame frame, NavigationView menu)
    {
        _frame = frame;
        _menu = menu;
    }

    /// <summary>The screen showing now.</summary>
    public string? CurrentPageKey { get; private set; }

    /// <summary>Raised after moving to a screen, with its key (the main window shows the menu once First run is done).</summary>
    public event Action<string>? Navigated;

    /// <param name="parameter">Passed to the page, such as the clean-up History opens with (View in History).</param>
    public void Navigate(string pageKey, object? parameter = null)
    {
        if (_frame is null || (pageKey == CurrentPageKey && parameter is null))
        {
            return;
        }

        CurrentPageKey = pageKey;
        switch (pageKey)
        {
            case PageKeys.Explorer:
                _frame.Navigate(typeof(ExplorerPage));
                break;
            case PageKeys.Scanning:
                _frame.Navigate(typeof(ScanningPage));
                break;
            case PageKeys.Suggestions:
                _frame.Navigate(typeof(SuggestionsPage));
                break;
            case PageKeys.History:
                _frame.Navigate(typeof(HistoryPage), parameter);
                break;
            case PageKeys.Settings:
                _frame.Navigate(typeof(SettingsPage));
                break;
            case PageKeys.CleanupResult:
                _frame.Navigate(typeof(CleanupResultPage));
                break;
            case PageKeys.FirstRun:
                _frame.Navigate(typeof(FirstRunPage));
                break;
            default:
                _frame.Navigate(typeof(HomePage));
                CurrentPageKey = pageKey = PageKeys.Home;
                break;
        }

        HighlightMenuItem(pageKey switch
        {
            PageKeys.Scanning => PageKeys.Home,
            PageKeys.CleanupResult => PageKeys.Explorer, // design 6
            _ => pageKey,
        });
        Navigated?.Invoke(pageKey);
    }

    private void HighlightMenuItem(string pageKey)
    {
        if (_menu is null)
        {
            return;
        }

        var item = _menu.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (string)i.Tag == pageKey);
        if (ReferenceEquals(_menu.SelectedItem, item))
        {
            return;
        }

        IsUpdatingMenu = true;
        try
        {
            _menu.SelectedItem = item;
        }
        finally
        {
            IsUpdatingMenu = false;
        }
    }
}
