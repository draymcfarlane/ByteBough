using Microsoft.UI.Xaml;

namespace ByteBough.App;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();

        // Our charts are small and redraw rarely, so draw them on the CPU instead of a GPU swap chain.
        LiveChartsCore.LiveCharts.RenderingSettings.UseGPU = false;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }
}
