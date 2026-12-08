using ByteBough.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ByteBough.App.Views;

public sealed partial class CleanupResultPage : Page
{
    public CleanupResultPage()
    {
        ViewModel = App.Services.GetRequiredService<CleanupResultViewModel>();
        InitializeComponent();
    }

    public CleanupResultViewModel ViewModel { get; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.Show();
    }
}
