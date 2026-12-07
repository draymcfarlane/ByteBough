namespace ByteBough.Core.Settings;

/// <summary>The user's choices from the Settings page.</summary>
/// <param name="SaveFullResults">Keep whole scan trees so recent scans reopen without scanning again; off keeps only a summary.</param>
/// <param name="ResultsFolder">Where result files go; null means ByteBough's own folder (%LOCALAPPDATA%\ByteBough\scans).</param>
public sealed record AppSettings(bool SaveFullResults = true, string? ResultsFolder = null);
