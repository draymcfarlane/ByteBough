using ByteBough.Core.Cleanup;

namespace ByteBough.Core.Settings;

/// <summary>The user's choices from the Settings page (and First run).</summary>
/// <param name="SaveFullResults">Keep whole scan trees so recent scans reopen without scanning again; off keeps only a summary.</param>
/// <param name="ResultsFolder">Where result files go; null means ByteBough's own folder (%LOCALAPPDATA%\ByteBough\scans).</param>
/// <param name="CheckForUpdates">Ask GitHub for a newer version when ByteBough starts and every 6 hours.</param>
public sealed record AppSettings(bool SaveFullResults = true, string? ResultsFolder = null, bool CheckForUpdates = true)
{
    /// <summary>Read the drive's file index (needs admin) instead of listing folders one by one.</summary>
    public bool FastScan { get; init; }

    /// <summary>Folders a scan lists but never reads ("Never scan these folders").</summary>
    public IReadOnlyList<string> NeverScan { get; init; } = [];

    /// <summary>Folders whose contents are labeled Your files ("Mark a folder as mine…").</summary>
    public IReadOnlyList<string> MineFolders { get; init; } = [];

    /// <summary>Where the review dialog starts: the Recycle Bin, or <see cref="DefaultFolder"/>.</summary>
    public CleanupDestination DefaultDestination { get; init; } = CleanupDestination.RecycleBin;

    public string? DefaultFolder { get; init; }

    /// <summary>Leave items too big for the Recycle Bin out up front, instead of warning about each one.</summary>
    public bool SkipTooBigForRecycleBin { get; init; } = true;

    public ThemeChoice Theme { get; init; } = ThemeChoice.System;

    /// <summary>False until the First run page has been answered.</summary>
    public bool FirstRunDone { get; init; }
}
