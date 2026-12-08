using System.Collections.ObjectModel;
using ByteBough.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>
/// A list of folders on the Settings page ("Never scan these folders", the folders marked as yours): a row with Remove
/// for each, and a button that adds one with the folder picker. Every change is saved at once. A folder already on the
/// list isn't added twice.
/// </summary>
/// <param name="read">Reads the list from the current settings.</param>
/// <param name="save">Saves a new list to the settings.</param>
public sealed partial class FolderListViewModel(
    IFolderPicker folderPicker,
    Func<IReadOnlyList<string>> read,
    Action<IReadOnlyList<string>> save) : ObservableObject
{
    public ObservableCollection<FolderRowViewModel> Folders { get; } = [];

    /// <summary>True while the list is empty, so the page shows its "None." line instead.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    /// <summary>Shows the list as it is in the settings now.</summary>
    public void Load() => Show(read());

    [RelayCommand]
    private async Task AddAsync()
    {
        if (await folderPicker.PickFolderAsync() is not { } folder)
        {
            return;
        }

        var list = read();
        if (list.Any(p => SamePath(p, folder)))
        {
            return;
        }

        Save([.. list, folder]);
    }

    private void Remove(FolderRowViewModel row) => Save([.. read().Where(p => !SamePath(p, row.Path))]);

    private void Save(IReadOnlyList<string> list)
    {
        save(list);
        Show(list);
    }

    private void Show(IReadOnlyList<string> list)
    {
        Folders.Clear();
        foreach (var path in list)
        {
            Folders.Add(new FolderRowViewModel(path, Remove));
        }

        IsEmpty = Folders.Count == 0;
    }

    /// <summary>Same folder, ignoring case and a trailing backslash (as scans and labels match them).</summary>
    private static bool SamePath(string a, string b) =>
        string.Equals(a.Trim().TrimEnd('\\'), b.Trim().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
}
