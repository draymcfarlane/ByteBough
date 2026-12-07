using Microsoft.Win32;

namespace ByteBough.Windows.Folders;

/// <summary>
/// Whether Windows keeps each file's "last opened" date up to date. Many PCs have this switched off to save
/// disk writes; then the date is usually just when the file was created or last changed, so ByteBough falls
/// back to the last-changed date and says so ("Last changed before ...").
/// </summary>
public static class LastAccessTracking
{
    private const string KeyPath = @"SYSTEM\CurrentControlSet\Control\FileSystem";
    private const string ValueName = "NtfsDisableLastAccessUpdate";

    /// <summary>Reads this PC's setting. Only reads the registry; never changes it.</summary>
    public static bool IsTracked()
    {
        using var key = Registry.LocalMachine.OpenSubKey(KeyPath);
        return IsTrackedFrom(key?.GetValue(ValueName) as int?);
    }

    /// <summary>
    /// The value's lowest bit is 1 when last-opened updates are off, in both the old style (0 or 1) and the
    /// newer "user managed" / "system managed" style (0x80000000 to 0x80000003). A missing value counts as off.
    /// </summary>
    public static bool IsTrackedFrom(int? value) => value is { } setting && (setting & 1) == 0;
}
