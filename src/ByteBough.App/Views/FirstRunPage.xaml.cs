using ByteBough.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.Views;

public sealed partial class FirstRunPage : Page
{
    public FirstRunPage()
    {
        ViewModel = App.Services.GetRequiredService<FirstRunViewModel>();
        InitializeComponent();
    }

    public FirstRunViewModel ViewModel { get; }
}
