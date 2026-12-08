using ByteBough.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ByteBough.App.Views;

public sealed partial class HistoryPage : Page
{
    // The row View in History opened, until it has been scrolled into view.
    private HistoryRowViewModel? _scrollTo;

    public HistoryPage()
    {
        ViewModel = App.Services.GetRequiredService<HistoryViewModel>();
        InitializeComponent();
        Loaded += (_, _) => ScrollToOpenedRow();
    }

    public HistoryViewModel ViewModel { get; }

    /// <summary>The parameter is a clean-up's batch id from the Result page's View in History: that row opens and scrolls into view.</summary>
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _scrollTo = await ViewModel.LoadAsync(e.Parameter as string);

        // The log can be read before the page has loaded; then Loaded does the scrolling.
        if (IsLoaded)
        {
            ScrollToOpenedRow();
        }
    }

    private void ScrollToOpenedRow()
    {
        if (_scrollTo is not { } row)
        {
            return;
        }

        _scrollTo = null;
        var element = RowsRepeater.GetOrCreateElement(ViewModel.Rows.IndexOf(row));
        element.UpdateLayout();
        element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.1, AnimationDesired = false });
    }
}
