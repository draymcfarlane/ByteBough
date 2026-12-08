using System.Collections.ObjectModel;
using System.Diagnostics;
using ByteBough.App.Services;
using ByteBough.Core.Cleanup;
using ByteBough.Core.Formatting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;

namespace ByteBough.App.ViewModels;

/// <summary>A chip's color: green when it's done, amber when it was left alone, red when it failed.</summary>
public enum OutcomeTone
{
    Good,
    Warning,
    Bad,
}

/// <summary>One row of "What happened": the item, its chip and its size.</summary>
public sealed record CleanupResultRow(string Title, string Chip, OutcomeTone Tone, string SizeText);

/// <summary>
/// The Result page (design 6): what was freed or moved, the drive before and after, and a chip for every item.
/// "View in History" waits for Phase 3 (call 20).
/// </summary>
public sealed partial class CleanupResultViewModel(CleanupService cleanups, NavigationService navigation) : ObservableObject
{
    private CleanupReport? _report;

    public ObservableCollection<CleanupResultRow> Rows { get; } = [];

    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    [ObservableProperty]
    public partial string Subtitle { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotSuccess))]
    public partial bool IsSuccess { get; private set; }

    public bool IsNotSuccess => !IsSuccess;

    [ObservableProperty]
    public partial bool HasBar { get; private set; }

    [ObservableProperty]
    public partial string BarLabel { get; private set; } = "";

    [ObservableProperty]
    public partial string FreeBeforeText { get; private set; } = "";

    [ObservableProperty]
    public partial string FreeAfterText { get; private set; } = "";

    /// <summary>The bar: used space after (grey), what was freed (green), what was already free (track).</summary>
    [ObservableProperty]
    public partial GridLength UsedWidth { get; private set; } = new(0, GridUnitType.Star);

    [ObservableProperty]
    public partial GridLength FreedWidth { get; private set; } = new(0, GridUnitType.Star);

    [ObservableProperty]
    public partial GridLength FreeWidth { get; private set; } = new(1, GridUnitType.Star);

    [ObservableProperty]
    public partial bool HasNote { get; private set; }

    public string NoteText => CleanupWording.RecycleBinNote;

    [ObservableProperty]
    public partial string OpenText { get; private set; } = "";

    public void Show()
    {
        _report = cleanups.LastReport;
        if (_report is not { } report)
        {
            return;
        }

        var summary = report.Summary;
        Title = CleanupWording.ResultTitle(report.Destination, report.Folder, report.Drive, summary);
        Subtitle = CleanupWording.ResultSubtitle(report.Destination, report.Folder, summary);
        IsSuccess = summary.AnythingWent;
        Rows.Clear();
        foreach (var row in summary.Rows)
        {
            Rows.Add(row.Partly
                ? new CleanupResultRow(row.Item.Title, CleanupWording.PartlyChip(report.Destination), OutcomeTone.Warning, ByteSize.Format(row.Size))
                : new CleanupResultRow(row.Item.Title, CleanupWording.Chip(row.Kind), ToneOf(row.Kind), ByteSize.Format(row.Size)));
        }

        if (report.Bar is { } bar)
        {
            var freed = Math.Max(0, bar.FreeAfter - bar.FreeBefore);
            HasBar = true;
            BarLabel = bar.Label;
            FreeBeforeText = $"{ByteSize.Format(bar.FreeBefore)} free → ";
            FreeAfterText = $"{ByteSize.Format(bar.FreeAfter)} free";
            UsedWidth = new GridLength(Math.Max(0, bar.TotalBytes - bar.FreeAfter), GridUnitType.Star);
            FreedWidth = new GridLength(freed, GridUnitType.Star);
            FreeWidth = new GridLength(Math.Max(0, bar.FreeBefore), GridUnitType.Star);
        }

        HasNote = report.Destination == CleanupDestination.RecycleBin && summary.AnythingWent;
        OpenText = report.Destination == CleanupDestination.RecycleBin ? "Open Recycle Bin" : "Open folder";
    }

    [RelayCommand]
    private void BackToExplorer() => navigation.Navigate(PageKeys.Explorer);

    /// <summary>Opens the Recycle Bin, or the folder the items went to, in File Explorer.</summary>
    [RelayCommand]
    private void Open()
    {
        if (_report is null)
        {
            return;
        }

        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
        start.ArgumentList.Add(_report.Destination == CleanupDestination.RecycleBin ? "shell:RecycleBinFolder" : _report.Folder ?? "");
        try
        {
            Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // File Explorer didn't start; nothing else to do.
        }
    }

    private static OutcomeTone ToneOf(OutcomeKind kind) => kind switch
    {
        OutcomeKind.Recycled or OutcomeKind.Moved => OutcomeTone.Good,
        OutcomeKind.Failed => OutcomeTone.Bad,
        _ => OutcomeTone.Warning,
    };
}
