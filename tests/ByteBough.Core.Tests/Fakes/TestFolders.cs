using ByteBough.Core.Labels;

namespace ByteBough.Core.Tests.Fakes;

/// <summary>Windows' folders for a made-up account "you" on C:, shared by the tests.</summary>
internal static class TestFolders
{
    public static readonly KnownFolders You = new(
        SystemDrive: @"C:\",
        Windows: @"C:\Windows",
        ProgramFiles: @"C:\Program Files",
        ProgramFilesX86: @"C:\Program Files (x86)",
        ProgramData: @"C:\ProgramData",
        UserProfile: @"C:\Users\you",
        RoamingAppData: @"C:\Users\you\AppData\Roaming",
        LocalAppData: @"C:\Users\you\AppData\Local",
        LocalLowAppData: @"C:\Users\you\AppData\LocalLow",
        Downloads: @"C:\Users\you\Downloads",
        Desktop: @"C:\Users\you\Desktop",
        Documents: @"C:\Users\you\Documents",
        Pictures: @"C:\Users\you\Pictures",
        Music: @"C:\Users\you\Music",
        Videos: @"C:\Users\you\Videos");
}
