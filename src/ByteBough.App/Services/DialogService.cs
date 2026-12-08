using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.Services;

/// <summary>Lets a view model ask a yes-or-no question in a dialog without knowing about windows.</summary>
public sealed class DialogService(WindowContext windowContext)
{
    /// <summary>
    /// Shows <paramref name="message"/> with a <paramref name="yes"/> button and a <paramref name="no"/> button,
    /// which is the default. True only when the user picks <paramref name="yes"/>.
    /// </summary>
    public async Task<bool> ConfirmAsync(string title, string message, string yes, string no)
    {
        if (windowContext.Window?.Content?.XamlRoot is not { } xamlRoot)
        {
            return false;
        }

        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = yes,
            CloseButtonText = no,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = xamlRoot,
        };
        ThemeService.Match(dialog);
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
