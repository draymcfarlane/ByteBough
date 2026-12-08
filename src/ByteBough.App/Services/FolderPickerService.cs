using Microsoft.UI.Xaml;
using Microsoft.Windows.Storage.Pickers;

namespace ByteBough.App.Services;

/// <summary>Lets a view model ask "which folder?" without knowing about windows.</summary>
public interface IFolderPicker
{
    /// <summary>The chosen folder's path, or null if the user cancelled.</summary>
    Task<string?> PickFolderAsync();
}

/// <summary>Holds the main window once it exists, for services that need it (like the folder picker).</summary>
public sealed class WindowContext
{
    private Window? _window;

    public Window? Window
    {
        get => _window;
        set
        {
            _window = value;
            Handle = value is null ? IntPtr.Zero : WinRT.Interop.WindowNative.GetWindowHandle(value);
        }
    }

    /// <summary>The window's handle (HWND), read once on the UI thread so background work can use it.</summary>
    public IntPtr Handle { get; private set; }
}

/// <summary>The standard Windows folder picker, from the Windows App SDK (works in unpackaged apps).</summary>
public sealed class FolderPickerService(WindowContext windowContext) : IFolderPicker
{
    public async Task<string?> PickFolderAsync()
    {
        if (windowContext.Window is not { } window)
        {
            return null;
        }

        var picker = new FolderPicker(window.AppWindow.Id) { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        var result = await picker.PickSingleFolderAsync();
        return result?.Path;
    }
}
