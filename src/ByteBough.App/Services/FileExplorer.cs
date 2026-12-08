using System.ComponentModel;
using System.Diagnostics;

namespace ByteBough.App.Services;

/// <summary>Opens a folder, or the Recycle Bin, in File Explorer (the Result page and History).</summary>
public static class FileExplorer
{
    /// <summary>What File Explorer calls the Recycle Bin.</summary>
    public const string RecycleBin = "shell:RecycleBinFolder";

    public static void Open(string folder)
    {
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
        start.ArgumentList.Add(folder);
        try
        {
            Process.Start(start);
        }
        catch (Win32Exception)
        {
            // File Explorer didn't start; nothing else to do.
        }
    }
}
