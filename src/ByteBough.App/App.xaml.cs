using ByteBough.App.Services;
using ByteBough.App.ViewModels;
using ByteBough.Core.Apps;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Drives;
using ByteBough.Core.Scanning;
using ByteBough.Core.Scans;
using ByteBough.Core.Suggestions;
using ByteBough.Windows.Apps;
using ByteBough.Windows.Cleanup;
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
        var window = new MainWindow(
            Services.GetRequiredService<NavigationService>(),
            Services.GetRequiredService<UpdateViewModel>(),
            Services.GetRequiredService<ThemeService>(),
            Services.GetRequiredService<SettingsService>(),
            Services.GetRequiredService<CleanupService>());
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
        services.AddSingleton<ThemeService>();
        services.AddSingleton(_ => new ScanResultsStore(SettingsService.AppDataFolder));
        services.AddSingleton<FolderLocationInfo>();
        services.AddSingleton<IFolderPicker, FolderPickerService>();
        services.AddSingleton<ISaveFilePicker, SaveFilePickerService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<IDriveProvider, DriveProvider>();
        services.AddSingleton<IInstalledAppsProvider, RegistryInstalledAppsProvider>();
        services.AddSingleton<KnownFoldersProvider>();
        services.AddSingleton<StandardScanner>();

        // Fast scan: an admin helper (ByteBough again, after Windows asks) reads drive indexes. Its prompt belongs to
        // ByteBough's window, so it comes up in front.
        services.AddSingleton(sp => new IndexHelperClient(new RunAsLauncher(() => sp.GetRequiredService<WindowContext>().Handle)));
        services.AddSingleton(sp => new FastScanner(sp.GetRequiredService<IndexHelperClient>(), FastScanner.CanFastScan,
            HelperIsSafeForThisBuild));
        services.AddSingleton<ScanService>();

        // The duplicate search reads files without downloading OneDrive's online-only ones.
        services.AddSingleton<IFileContents, NoRecallFileContents>();
        services.AddSingleton<SuggestionsService>();
        services.AddSingleton<UpdateService>();

        // Clean-up: the log in ByteBough's folder, and the lock that keeps a development build in its playground.
        services.AddSingleton(_ => new CleanupLog(SettingsService.AppDataFolder));
        services.AddSingleton(_ => CleanupLockForThisBuild());
        services.AddSingleton<IVolumeInfo, VolumeInfo>();
        services.AddSingleton<CleanupService>();
        services.AddSingleton<CleanupFlow>();

        // One shared instance: the sidebar card, the update dialog and Settings show the same state.
        services.AddSingleton<UpdateViewModel>();

        // Transient: a fresh view model each time a screen opens.
        services.AddTransient<FirstRunViewModel>();
        services.AddTransient<HomeViewModel>();
        services.AddTransient<ScanningViewModel>();
        services.AddTransient<ExplorerViewModel>();
        services.AddTransient<SuggestionsViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<CleanupResultViewModel>();
        services.AddTransient<HistoryViewModel>();

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// A Debug build (<c>dotnet run</c>) only cleans the playground (%USERPROFILE%\ByteBough-Playground) and the
    /// tests' temp folders (call 22). Only the Release build, the one the installer ships, can clean real files.
    /// </summary>
    /// <summary>
    /// Whether fast scan's admin helper may start from this copy of ByteBough. An installed copy must be in a folder
    /// only admins can change (an all-users install). A development build runs from bin\Debug, which is always yours
    /// to change, so it skips the check, like the clean-up lock below.
    /// </summary>
    private static bool HelperIsSafeForThisBuild()
    {
#if DEBUG
        return true;
#else
        return HelperFolder.IsSafe(Environment.ProcessPath);
#endif
    }

    private static CleanupLock CleanupLockForThisBuild()
    {
#if DEBUG
        return CleanupLock.Development(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Path.GetTempPath());
#else
        return CleanupLock.None;
#endif
    }
}
