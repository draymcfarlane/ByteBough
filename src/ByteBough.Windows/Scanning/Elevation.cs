namespace ByteBough.Windows.Scanning;

/// <summary>Whether ByteBough is running with admin rights ("elevated", after a Yes on Windows' admin prompt).</summary>
public static class Elevation
{
    public static bool IsElevated => Environment.IsPrivilegedProcess;
}
