using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>One row of a folder list on the Settings page: the folder's path and its Remove button.</summary>
public sealed partial class FolderRowViewModel(string path, Action<FolderRowViewModel> remove)
{
    public string Path { get; } = path;

    /// <summary>What a screen reader says for the row's Remove button.</summary>
    public string RemoveLabel => $"Remove {Path}";

    [RelayCommand]
    private void Remove() => remove(this);
}
