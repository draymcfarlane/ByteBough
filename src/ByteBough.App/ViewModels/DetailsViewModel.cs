using System.Diagnostics;
using System.Globalization;
using ByteBough.Core.Formatting;
using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ByteBough.App.ViewModels;

/// <summary>The details card: what the chosen item is, how big, and why it has its label.</summary>
public sealed partial class DetailsViewModel : ObservableObject
{
    private string? _path;

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    /// <summary>Size on disk: the space the item really takes.</summary>
    [ObservableProperty]
    public partial string SizeText { get; set; } = "";

    /// <summary>Shown when the file contents' size differs from the space on disk (compressed or online-only files).</summary>
    [ObservableProperty]
    public partial string ActualSizeText { get; set; } = "";

    [ObservableProperty]
    public partial bool HasActualSize { get; set; }

    [ObservableProperty]
    public partial LabelKind ChipKind { get; set; }

    [ObservableProperty]
    public partial string ChipText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsFolder { get; set; }

    [ObservableProperty]
    public partial string FilesText { get; set; } = "";

    [ObservableProperty]
    public partial string FoldersText { get; set; } = "";

    [ObservableProperty]
    public partial string LastChangedText { get; set; } = "";

    [ObservableProperty]
    public partial string PathText { get; set; } = "";

    [ObservableProperty]
    public partial string Reason { get; set; } = "";

    [ObservableProperty]
    public partial bool CouldNotRead { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenInFileExplorerCommand))]
    public partial bool CanOpen { get; set; }

    public void Show(ScanNode node)
    {
        bool isRoot = node.Parent is null;
        Name = isRoot ? node.FullPath : node.Name;
        SizeText = node.NotScanned ? TreeRowViewModel.NotScannedSize : ByteSize.Format(node.SizeOnDisk);
        ActualSizeText = ByteSize.Format(node.LogicalSize);
        HasActualSize = ActualSizeText != SizeText && node.Kind != NodeKind.UnreadableSpace && !node.NotScanned; // only when it reads differently
        ChipKind = node.Label.Kind;
        ChipText = node.Label.Chip;
        IsFolder = node.IsFolder;
        FilesText = CountFormat.Full(node.FileCount);
        FoldersText = CountFormat.Full(node.FolderCount);
        LastChangedText = node.LastWriteUtc.Year > 1601
            ? node.LastWriteUtc.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture)
            : "—";
        PathText = node.Kind == NodeKind.UnreadableSpace ? "" : node.FullPath;
        Reason = node.Label.Reason;
        CouldNotRead = node.CouldNotRead;

        _path = node.Kind == NodeKind.UnreadableSpace ? null : node.FullPath;
        CanOpen = _path is not null;
    }

    /// <summary>Opens File Explorer with the item selected. Only opens a window; nothing is changed.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void OpenInFileExplorer()
    {
        if (_path is null)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_path}\"") { UseShellExecute = false })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // File Explorer didn't start; nothing else to do.
        }
    }
}
