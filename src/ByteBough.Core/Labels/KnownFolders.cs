namespace ByteBough.Core.Labels;

/// <summary>Where Windows keeps things on this PC, for this account. Paths have no trailing backslash, except a drive root.</summary>
public sealed record KnownFolders(
    string SystemDrive,
    string Windows,
    string ProgramFiles,
    string ProgramFilesX86,
    string ProgramData,
    string UserProfile,
    string RoamingAppData,
    string LocalAppData,
    string LocalLowAppData,
    string Downloads,
    string Desktop,
    string Documents,
    string Pictures,
    string Music,
    string Videos);
