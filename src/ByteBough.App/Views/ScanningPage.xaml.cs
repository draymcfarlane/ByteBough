using ByteBough.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ByteBough.App.Views;

public sealed partial class ScanningPage : Page
{
    public ScanningPage()
    {
        ViewModel = App.Services.GetRequiredService<ScanningViewModel>();
        InitializeComponent();
    }

    public ScanningViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.ShowAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel.Hide();
        base.OnNavigatedFrom(e);
    }
}
