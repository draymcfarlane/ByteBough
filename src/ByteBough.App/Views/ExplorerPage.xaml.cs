using ByteBough.App.ViewModels;
using LiveChartsCore.Kernel;
using LiveChartsCore.Kernel.Sketches;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ByteBough.App.Views;

public sealed partial class ExplorerPage : Page
{
    public ExplorerPage()
    {
        ViewModel = App.Services.GetRequiredService<ExplorerViewModel>();
        InitializeComponent();
        ViewModel.RevealRequested += row =>
        {
            Tree.SelectedItem = row;
            Tree.ScrollIntoView(row);
        };
        Donut.DataPointerDown += Donut_DataPointerDown;

        // The donut's colours are drawn, not themed resources, so tell it which theme to draw in.
        Loaded += (_, _) => ViewModel.Pie.SetTheme(ActualTheme != ElementTheme.Light);
        ActualThemeChanged += (_, _) => ViewModel.Pie.SetTheme(ActualTheme != ElementTheme.Light);
    }

    public ExplorerViewModel ViewModel { get; }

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

    private void Tree_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.Select(Tree.SelectedItem as TreeRowViewModel);

    private void Crumbs_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args) =>
        ViewModel.OpenCrumb(args.Index);

    // LiveCharts may raise this off the UI thread, so hop back before touching the view model.
    private void Donut_DataPointerDown(IChartView chart, IEnumerable<ChartPoint> points)
    {
        var series = points.FirstOrDefault()?.Context.Series;
        DispatcherQueue.TryEnqueue(() => ViewModel.OpenSlice(series));
    }
}
