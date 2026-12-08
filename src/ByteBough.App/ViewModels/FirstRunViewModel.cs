using ByteBough.App.Services;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>
/// First run (design 0): the welcome, and whether to turn on fast scan. Either button finishes First run
/// and goes Home. Closing ByteBough before choosing shows the page again next time.
/// </summary>
public sealed partial class FirstRunViewModel(SettingsService settings, NavigationService navigation)
{
    /// <summary>Use fast scan: Windows asks for admin when a scan starts, not now.</summary>
    [RelayCommand]
    private void UseFastScan() => Finish(fastScan: true);

    [RelayCommand]
    private void StandardScan() => Finish(fastScan: false);

    private void Finish(bool fastScan)
    {
        settings.Save(settings.Current with { FastScan = fastScan, FirstRunDone = true });
        navigation.Navigate(PageKeys.Home);
    }
}
