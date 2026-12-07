using System.Runtime.InteropServices;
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

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "ByteBough.ico"));
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(DesignWidth * scale), (int)(DesignHeight * scale)));

        Nav.SelectedItem = Nav.MenuItems[0];
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string tag })
        {
            return;
        }

        switch (tag)
        {
            case "Explorer":
                ContentFrame.Navigate(typeof(ExplorerPage));
                break;
            case "Suggestions":
                ContentFrame.Navigate(typeof(PlaceholderPage), new PlaceholderInfo("Suggestions", "Arrives in Phase 2."));
                break;
            case "History":
                ContentFrame.Navigate(typeof(PlaceholderPage), new PlaceholderInfo("History", "Arrives in Phase 3."));
                break;
            case "Settings":
                ContentFrame.Navigate(typeof(PlaceholderPage), new PlaceholderInfo("Settings", "Arrives later in Phase 1."));
                break;
            default:
                ContentFrame.Navigate(typeof(PlaceholderPage), new PlaceholderInfo("What do you want to scan?", "The drive picker arrives later in Phase 1."));
                break;
        }
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(IntPtr hwnd);
}
