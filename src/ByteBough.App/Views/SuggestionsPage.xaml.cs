using ByteBough.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ByteBough.App.Views;

public sealed partial class SuggestionsPage : Page
{
    public SuggestionsPage()
    {
        ViewModel = App.Services.GetRequiredService<SuggestionsViewModel>();
        InitializeComponent();
    }

    public SuggestionsViewModel ViewModel { get; }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.Show();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel.Hide();
        base.OnNavigatedFrom(e);
    }
}
