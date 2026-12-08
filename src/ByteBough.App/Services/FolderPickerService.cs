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

/// <summary>Lets a view model ask "save it where?" without knowing about windows.</summary>
public interface ISaveFilePicker
{
    /// <summary>The chosen file's path, or null if the user cancelled.</summary>
    /// <param name="suggestedName">The file name the picker starts with, without its extension.</param>
    /// <param name="typeName">What the file type is called in the picker ("CSV file").</param>
    /// <param name="extension">The file type's extension, with its dot (".csv").</param>
    Task<string?> PickSaveFileAsync(string suggestedName, string typeName, string extension);
}

/// <summary>The standard Windows save picker, from the Windows App SDK. It asks before replacing a file.</summary>
public sealed class SaveFilePickerService(WindowContext windowContext) : ISaveFilePicker
{
    public async Task<string?> PickSaveFileAsync(string suggestedName, string typeName, string extension)
    {
        if (windowContext.Window is not { } window)
        {
            return null;
        }

        var picker = new FileSavePicker(window.AppWindow.Id)
        {
            SuggestedFileName = suggestedName,
            DefaultFileExtension = extension,
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
        };
        picker.FileTypeChoices.Add(typeName, [extension]);
        var result = await picker.PickSaveFileAsync();
        return result?.Path;
    }
}
