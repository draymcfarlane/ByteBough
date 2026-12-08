using ByteBough.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.Views;

/// <summary>
/// The clean-up dialog: Step 1 (review), Step 2 (the second confirmation), then progress. It can't be closed
/// while files are moving; it closes by itself when the run ends.
/// </summary>
public sealed partial class CleanupReviewDialog : ContentDialog
{
    private bool _finished;

    public CleanupReviewDialog(CleanupReviewViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();

        ViewModel.Finished += () =>
        {
            _finished = true;
            Hide();
        };
        Closing += OnClosing;
    }

    public CleanupReviewViewModel ViewModel { get; }

    private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        // Escape can't close it mid-run; Cancel stops it before the next item instead.
        if (ViewModel.IsRunning && !_finished)
        {
            args.Cancel = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Hide();

    private void CancelRun_Click(object sender, RoutedEventArgs e) => ViewModel.CancelRun();
}
