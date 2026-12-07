namespace ByteBough.Core.Labels;

/// <summary>An app from the Windows "Installed apps" list (the registry's Uninstall keys).</summary>
public sealed record InstalledApp(string Name, string? Publisher, string? InstallFolder);
