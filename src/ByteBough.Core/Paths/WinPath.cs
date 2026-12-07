namespace ByteBough.Core.Paths;

/// <summary>
/// Windows-style path helpers that behave the same on every OS. Core can't use System.IO.Path
/// for these: on Linux (Docker) it would treat '\' as an ordinary character.
/// </summary>
public static class WinPath
{
    public const char Separator = '\\';

    public static string Combine(string folder, string name) =>
        folder.EndsWith(Separator) ? folder + name : folder + Separator + name;

    /// <summary>True when <paramref name="path"/> is <paramref name="root"/> or anywhere inside it. Ignores case.</summary>
    public static bool IsSameOrUnder(string path, string root)
    {
        var p = path.TrimEnd(Separator);
        var r = root.TrimEnd(Separator);

        if (!p.StartsWith(r, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // "C:\WindowsApps" starts with "C:\Windows" but isn't inside it: the next character must be a separator.
        return p.Length == r.Length || p[r.Length] == Separator;
    }

    /// <summary>The last part of a path ("you" for C:\Users\you). A drive root is its own name ("C:\").</summary>
    public static string GetName(string path)
    {
        var trimmed = path.TrimEnd(Separator);
        var lastSeparator = trimmed.LastIndexOf(Separator);
        return lastSeparator < 0 ? path : trimmed[(lastSeparator + 1)..];
    }
}
