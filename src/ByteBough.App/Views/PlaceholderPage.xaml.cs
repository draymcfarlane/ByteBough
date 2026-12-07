using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ByteBough.App.Views;

/// <summary>What to show on a page that isn't built yet.</summary>
public sealed record PlaceholderInfo(string Title, string Message);

public sealed partial class PlaceholderPage : Page
{
    public PlaceholderPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is PlaceholderInfo info)
        {
            TitleText.Text = info.Title;
            MessageText.Text = info.Message;
        }
    }
}
