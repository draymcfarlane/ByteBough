using System.Runtime.InteropServices;
using ByteBough.Core.Labels;
using static ByteBough.Windows.Interop.NativeMethods;

namespace ByteBough.Windows.Folders;

/// <summary>
/// Finds Windows' folders for this PC and account. Uses SHGetKnownFolderPath, so a Downloads folder
/// the user moved to D:\ is still found (environment variables and "C:\Users\name\Downloads" guesses miss that).
/// </summary>
public sealed class KnownFoldersProvider
{
    // FOLDERID_* values from KnownFolders.h.
    private static readonly Guid WindowsId = new("F38BF404-1D43-42F2-9305-67DE0B28FC23");
    private static readonly Guid ProgramFilesId = new("905E63B6-C1BF-494E-B29C-65B732D3D21A");
    private static readonly Guid ProgramFilesX86Id = new("7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E");
    private static readonly Guid ProgramDataId = new("62AB5D82-FDC1-4DC3-A9DD-070D1D495D97");
    private static readonly Guid ProfileId = new("5E6C858F-0E22-4760-9AFE-EA3317B67173");
    private static readonly Guid RoamingAppDataId = new("3EB685DB-65F9-4CF6-A03A-E3EF65729F3D");
    private static readonly Guid LocalAppDataId = new("F1B32785-6FBA-4FCF-9D55-7B8E7F157091");
    private static readonly Guid LocalAppDataLowId = new("A520A1A4-1780-4FF6-BD18-167343C5AF16");
    private static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B");
    private static readonly Guid DesktopId = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");
    private static readonly Guid DocumentsId = new("FDD39AD0-238F-46AF-ADB4-6C85480369C7");
    private static readonly Guid PicturesId = new("33E28130-4E1E-4676-835A-98395C3BC3BB");
    private static readonly Guid MusicId = new("4BD8D571-6D19-48D3-BE97-422220080E43");
    private static readonly Guid VideosId = new("18989B1D-99B5-455B-841C-AB7C74E4DDFC");

    public KnownFolders Get()
    {
        var windows = Find(WindowsId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!;
        var profile = Find(ProfileId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))!;
        var local = Find(LocalAppDataId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))!;

        return new KnownFolders(
            SystemDrive: Path.GetPathRoot(windows) ?? @"C:\",
            Windows: windows,
            ProgramFiles: Find(ProgramFilesId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))!,
            ProgramFilesX86: Find(ProgramFilesX86Id) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86))!,
            ProgramData: Find(ProgramDataId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData))!,
            UserProfile: profile,
            RoamingAppData: Find(RoamingAppDataId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData))!,
            LocalAppData: local,
            LocalLowAppData: Find(LocalAppDataLowId) ?? Path.Combine(Path.GetDirectoryName(local)!, "LocalLow"),
            Downloads: Find(DownloadsId) ?? Path.Combine(profile, "Downloads"),
            Desktop: Find(DesktopId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)) ?? Path.Combine(profile, "Desktop"),
            Documents: Find(DocumentsId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)) ?? Path.Combine(profile, "Documents"),
            Pictures: Find(PicturesId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)) ?? Path.Combine(profile, "Pictures"),
            Music: Find(MusicId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)) ?? Path.Combine(profile, "Music"),
            Videos: Find(VideosId) ?? Tidy(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)) ?? Path.Combine(profile, "Videos"));
    }

    private static unsafe string? Find(Guid folderId)
    {
        var result = SHGetKnownFolderPath(&folderId, 0, IntPtr.Zero, out var pathPointer);
        try
        {
            return result == 0 ? Tidy(Marshal.PtrToStringUni(pathPointer)) : null;
        }
        finally
        {
            Marshal.FreeCoTaskMem(pathPointer); // Windows allocated the string; we must free it, even on failure
        }
    }

    private static string? Tidy(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        return path.Length <= 3 ? path : path.TrimEnd('\\');
    }
}
