using ByteBough.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ByteBough.App.Views;

public sealed partial class HomePage : Page
{
    public HomePage()
    {
        ViewModel = App.Services.GetRequiredService<HomeViewModel>();
        InitializeComponent();
    }

    public HomeViewModel ViewModel { get; }

    /// <summary>
    /// The usage bar is green, or amber once the drive is 80% full. A style rather than a brush, so the bar
    /// follows the window's theme (see Styles/Theme.xaml).
    /// </summary>
    public static Style BarStyle(bool isNearlyFull) =>
        (Style)Application.Current.Resources[isNearlyFull ? "BarFillWarningStyle" : "BarFillStyle"];

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync();
    }
}
