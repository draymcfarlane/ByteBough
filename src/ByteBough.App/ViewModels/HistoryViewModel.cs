using System.Collections.ObjectModel;
using ByteBough.App.Services;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Formatting;
using ByteBough.Core.Settings;
using ByteBough.Windows.Folders;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Controls;

namespace ByteBough.App.ViewModels;

/// <summary>
/// History (design 7): every clean-up in the local log, newest first, with what went where, and an export of the
/// whole log as CSV. It only lists; restoring is done in the Recycle Bin or the folder (call 17).
/// </summary>
public sealed partial class HistoryViewModel(
    CleanupLog log,
    ISaveFilePicker savePicker,
    FolderLocationInfo locations,
    DialogService dialogs) : ObservableObject
{
    public const string ExportName = "bytebough-cleanup-log";
    public const string CouldNotRead = "ByteBough couldn't read the clean-up log. Try again in a moment.";
    public const string CouldNotSave = "ByteBough couldn't save the log there. Pick another folder.";

    public ObservableCollection<HistoryRowViewModel> Rows { get; } = [];

    public string EmptyText => HistoryWording.Empty;

    [ObservableProperty]
    public partial string FreedTotalText { get; private set; } = ByteSize.Format(0);

    [ObservableProperty]
    public partial string CountText { get; private set; } = "0";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows))]
    public partial bool IsEmpty { get; private set; }

    public bool HasRows => !IsEmpty;

    [ObservableProperty]
    public partial bool HasMessage { get; private set; }

    [ObservableProperty]
    public partial string MessageText { get; private set; } = "";

    [ObservableProperty]
    public partial InfoBarSeverity MessageSeverity { get; private set; }

    /// <summary>Reads the log in the background and lists it. Returns the row for <paramref name="open"/> (a batch id), opened.</summary>
    public async Task<HistoryRowViewModel?> LoadAsync(string? open)
    {
        CleanupHistory history;
        try
        {
            history = await Task.Run(() => CleanupHistory.From(log.ReadAll()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            history = new CleanupHistory([], 0);
            ShowMessage(CouldNotRead, InfoBarSeverity.Error);
        }

        var now = DateTime.Now;
        Rows.Clear();
        foreach (var batch in history.Batches)
        {
            Rows.Add(new HistoryRowViewModel(batch, HistoryWording.When(batch.WhenUtc.ToLocalTime(), now), ExportAsync));
        }

        FreedTotalText = ByteSize.Format(history.FreedTotal);
        CountText = CountFormat.Full(history.Batches.Count);
        IsEmpty = Rows.Count == 0;

        var row = open is null ? null : Rows.FirstOrDefault(r => r.Id == open);
        if (row is not null)
        {
            row.IsExpanded = true;
        }

        return row;
    }

    /// <summary>Export log (.csv): the whole log, to a file the user picks. A cloud or network folder is warned about first.</summary>
    private async Task ExportAsync()
    {
        if (await savePicker.PickSaveFileAsync(ExportName, "CSV file", ".csv") is not { } file)
        {
            return;
        }

        var folder = Path.GetDirectoryName(file) ?? file;
        var problem = SaveFolderCheck.Check(folder, locations.CloudRoots(), locations.IsNetworkDrive(folder));
        if (problem != SaveFolderProblem.None)
        {
            var (title, message) = problem == SaveFolderProblem.CloudSynced
                ? ("Save the log to a cloud folder?", $"{folder} syncs to the cloud, so the file names and paths in the log would leave this PC.")
                : ("Save the log to a network folder?", $"{folder} is on another computer, so the file names and paths in the log would leave this PC.");
            if (!await dialogs.ConfirmAsync(title, message, "Save anyway", "Cancel"))
            {
                return;
            }
        }

        try
        {
            await Task.Run(() =>
            {
                var entries = log.ReadAll();
                using var stream = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Read);
                CleanupLogCsv.Save(entries, stream);
            });
            ShowMessage($"Saved the log to {file}.", InfoBarSeverity.Success);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowMessage(CouldNotSave, InfoBarSeverity.Error);
        }
    }

    private void ShowMessage(string text, InfoBarSeverity severity)
    {
        MessageText = text;
        MessageSeverity = severity;
        HasMessage = true;
    }
}
