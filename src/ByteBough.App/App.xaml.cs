using ByteBough.App.Services;
using ByteBough.App.ViewModels;
using ByteBough.Core.Apps;
using ByteBough.Core.Drives;
using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Core.Suggestions;
using ByteBough.Windows.Apps;
using ByteBough.Windows.Drives;
using ByteBough.Windows.Files;
using ByteBough.Windows.Folders;
using ByteBough.Windows.Scanning;
using Microsoft.Extensions.DependencyInjection;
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

        Services = ConfigureServices();
    }

    /// <summary>Hands out the app's services and view models (dependency injection).</summary>
    public static IServiceProvider Services { get; private set; } = null!;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var window = new MainWindow(Services.GetRequiredService<NavigationService>(), Services.GetRequiredService<UpdateViewModel>());
        Services.GetRequiredService<WindowContext>().Window = window;
        _window = window;
        _window.Activate();
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        // Singletons: one shared instance for the whole run.
        services.AddSingleton<WindowContext>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<AppState>();
        services.AddSingleton<SettingsService>();
        services.AddSingleton(_ => new ScanResultsStore(SettingsService.AppDataFolder));
        services.AddSingleton<FolderLocationInfo>();
        services.AddSingleton<IFolderPicker, FolderPickerService>();
        services.AddSingleton<IDriveProvider, DriveProvider>();
        services.AddSingleton<IInstalledAppsProvider, RegistryInstalledAppsProvider>();
        services.AddSingleton<KnownFoldersProvider>();
        services.AddSingleton<IFileSystemScanner, StandardScanner>();
        services.AddSingleton<ScanService>();

        // The duplicate search reads files without downloading OneDrive's online-only ones.
        services.AddSingleton<IFileContents, NoRecallFileContents>();
        services.AddSingleton<SuggestionsService>();
        services.AddSingleton<UpdateService>();

        // One shared instance: the sidebar card, the update dialog and Settings show the same state.
        services.AddSingleton<UpdateViewModel>();

        // Transient: a fresh view model each time a screen opens.
        services.AddTransient<HomeViewModel>();
        services.AddTransient<ScanningViewModel>();
        services.AddTransient<ExplorerViewModel>();
        services.AddTransient<SuggestionsViewModel>();
        services.AddTransient<SettingsViewModel>();

        return services.BuildServiceProvider();
    }
}
