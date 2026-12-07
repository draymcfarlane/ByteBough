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
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(DesignWidth * scale), (int)(DesignHeight * scale)));

        _navigation.Attach(ContentFrame, Nav);
        _navigation.Navigate(PageKeys.Home);

        Updates.DialogRequested += async (_, startDownload) => await ShowUpdateDialogAsync(startDownload);
        Updates.Start(DispatcherQueue);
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
