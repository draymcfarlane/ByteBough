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
            Downloads: Find(DownloadsId) ?? Path.Combine(profile, "Downloads"));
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
