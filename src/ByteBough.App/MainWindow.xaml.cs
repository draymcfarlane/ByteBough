using System.Runtime.InteropServices;
using ByteBough.App.Services;
using ByteBough.App.ViewModels;
using ByteBough.App.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace ByteBough.App;

public sealed partial class MainWindow : Window
{
    // The designs are drawn at 1280 x 820; open at that size in device-independent pixels.
    private const int DesignWidth = 1280;
    private const int DesignHeight = 820;

    private readonly NavigationService _navigation;

    public MainWindow(NavigationService navigation, UpdateViewModel updates)
    {
        Updates = updates;
        InitializeComponent();
        _navigation = navigation;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "ByteBough.ico"));
        // The TitleBar above holds only the icon and the name, so it is Windows' standard 32 px tall. The minimize,
        // maximize and close buttons must be the same height, or they hang down over the page ("Tall" is 48 px).
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        StyleCaptionButtons(AppWindow.TitleBar);

        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(DesignWidth * scale), (int)(DesignHeight * scale)));

        _navigation.Attach(ContentFrame, Nav);
        _navigation.Navigate(PageKeys.Home);

        Updates.DialogRequested += async (_, startDownload) => await ShowUpdateDialogAsync(startDownload);
        Updates.Start(DispatcherQueue);
    }

    // Windows draws the minimize, maximize and close buttons itself, and its defaults darken them on hover.
    // Match ByteBough's dark theme instead: see-through at rest, the faint light wash WinUI uses for hover
    // and press, dimmed glyphs while the window isn't active. (Close still turns red on hover; Windows does that.)
    private static void StyleCaptionButtons(AppWindowTitleBar bar)
    {
        bar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonHoverBackgroundColor = Microsoft.UI.ColorHelper.FromArgb(0x0F, 0xFF, 0xFF, 0xFF);
        bar.ButtonPressedBackgroundColor = Microsoft.UI.ColorHelper.FromArgb(0x0A, 0xFF, 0xFF, 0xFF);
        bar.ButtonForegroundColor = Microsoft.UI.Colors.White;
        bar.ButtonHoverForegroundColor = Microsoft.UI.Colors.White;
        bar.ButtonPressedForegroundColor = Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xC8, 0xC8, 0xC8);
        bar.ButtonInactiveForegroundColor = Microsoft.UI.ColorHelper.FromArgb(0xFF, 0x71, 0x71, 0x71);
    }

    /// <summary>The sidebar's "Update available" card, the update dialog and Settings all share this.</summary>
    public UpdateViewModel Updates { get; }

    private async Task ShowUpdateDialogAsync(bool startDownload)
    {
        if (Updates.IsDialogOpen || Content?.XamlRoot is not { } xamlRoot)
        {
            return;
        }

        Updates.IsDialogOpen = true;
        try
        {
            await new UpdateDialog(Updates, startDownload) { XamlRoot = xamlRoot }.ShowAsync();
        }
        catch (COMException)
        {
            // Another dialog is open (WinUI shows one at a time). The sidebar card still offers the update.
        }
        finally
        {
            Updates.IsDialogOpen = false;
        }
    }

    // ItemInvoked fires on every click, even on the item that's already highlighted
    // (Home stays highlighted on the Scanning screen, and clicking it must still go back to Home).
    private void Nav_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer is NavigationViewItem { Tag: string pageKey })
        {
            _navigation.Navigate(pageKey);
        }
    }

    // Keyboard and accessibility tools can change the selection without a click.
    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        // Ignore the highlight changes NavigationService makes itself.
        if (!_navigation.IsUpdatingMenu && args.SelectedItem is NavigationViewItem { Tag: string pageKey })
        {
            _navigation.Navigate(pageKey);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(IntPtr hwnd);
}
