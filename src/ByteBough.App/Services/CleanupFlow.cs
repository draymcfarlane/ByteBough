using System.Runtime.InteropServices;
using ByteBough.App.ViewModels;
using ByteBough.App.Views;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Scanning;

namespace ByteBough.App.Services;

/// <summary>
/// Explorer's and Suggestions' Clean up…: the two-step dialog, then the Result page once something ran.
/// Cancel or Back out of the dialog and nothing happens.
/// </summary>
public sealed class CleanupFlow(
    WindowContext windowContext,
    NavigationService navigation,
    CleanupService cleanups,
    IFolderPicker folderPicker,
    SettingsService settings)
{
    public async Task StartAsync(ScanSession session, IReadOnlyList<CleanupItem> items)
    {
        if (items.Count == 0 || cleanups.IsRunning || windowContext.Window?.Content?.XamlRoot is not { } xamlRoot)
        {
            return;
        }

        var review = new CleanupReviewViewModel(cleanups, folderPicker);
        await review.StartAsync(session, items, settings.Current);
        try
        {
            var dialog = new CleanupReviewDialog(review) { XamlRoot = xamlRoot };
            ThemeService.Match(dialog);
            await dialog.ShowAsync();
        }
        catch (COMException)
        {
            return; // another dialog is open (WinUI shows one at a time)
        }

        if (review.Report is not null)
        {
            navigation.Navigate(PageKeys.CleanupResult);
        }
    }
}
