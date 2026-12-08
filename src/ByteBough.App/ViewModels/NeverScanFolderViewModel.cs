using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>One row of Settings' "Never scan these folders" list.</summary>
public sealed partial class NeverScanFolderViewModel(string path, Action<NeverScanFolderViewModel> remove)
{
    public string Path { get; } = path;

    /// <summary>What a screen reader says for the row's Remove button.</summary>
    public string RemoveLabel => $"Remove {Path}";

    [RelayCommand]
    private void Remove() => remove(this);
}
