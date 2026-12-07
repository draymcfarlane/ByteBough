using ByteBough.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.Views;

/// <summary>
/// "A new version is ready": the notes, then Later or Update now. It stays open while the update downloads,
/// so progress and errors show in one place. WinUI shows one ContentDialog at a time.
/// </summary>
public sealed partial class UpdateDialog : ContentDialog
{
    private readonly bool _startDownload;

    public UpdateDialog(UpdateViewModel viewModel, bool startDownload)
    {
        ViewModel = viewModel;
        _startDownload = startDownload;
        InitializeComponent();

        Opened += OnOpened;
        PrimaryButtonClick += OnPrimaryButtonClick;
        CloseButtonClick += OnCloseButtonClick;
        Closing += OnClosing;
        Closed += (_, _) => ViewModel.PutOff();
    }

    public UpdateViewModel ViewModel { get; }

    public Visibility IsBusy(bool downloading, bool installing) =>
        downloading || installing ? Visibility.Visible : Visibility.Collapsed;

    private async void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        if (_startDownload)
        {
            await ViewModel.UpdateNowAsync();
        }
    }

    private async void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // Stay open: the download's progress and any error show here.
        args.Cancel = ViewModel.CanInstall;
        await ViewModel.UpdateNowAsync();
    }

    private void OnCloseButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (ViewModel.IsDownloading)
        {
            ViewModel.CancelDownload();
        }
    }

    private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        // Once Setup has started, ByteBough is about to close; the dialog stays until then.
        if (ViewModel.IsInstalling)
        {
            args.Cancel = true;
        }
    }
}
