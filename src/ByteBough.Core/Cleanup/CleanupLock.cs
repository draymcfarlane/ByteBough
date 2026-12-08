using ByteBough.Core.Paths;

namespace ByteBough.Core.Cleanup;

/// <summary>
/// Safety rule 7 in code. A development build (<c>dotnet run</c>) may clean only the playground
/// (%USERPROFILE%\ByteBough-Playground) and the tests' own folders (%TEMP%\ByteBough.Tests); everything else is
/// "Blocked: development build". The installed Release build uses <see cref="None"/>.
/// </summary>
public sealed class CleanupLock
{
    public const string PlaygroundName = "ByteBough-Playground";
    public const string TestsFolderName = "ByteBough.Tests";

    private readonly string[]? _allowed;

    private CleanupLock(string[]? allowed) => _allowed = allowed;

    /// <summary>No lock: the Release build.</summary>
    public static CleanupLock None { get; } = new(null);

    public static CleanupLock Development(string profilePath, string tempPath) => new(
    [
        WinPath.Combine(profilePath.TrimEnd(WinPath.Separator), PlaygroundName),
        WinPath.Combine(tempPath.TrimEnd(WinPath.Separator), TestsFolderName),
    ]);

    public bool IsDevelopment => _allowed is not null;

    public bool Allows(string path) =>
        _allowed is null || (IsPlainFullPath(path) && _allowed.Any(root => WinPath.IsSameOrUnder(path, root)));

    /// <summary>
    /// "C:\…" with only backslashes and no "." or ".." parts. Anything else could point outside the folder it
    /// seems to name ("Playground\..\Documents"), so the lock refuses it rather than work out where it leads.
    /// </summary>
    private static bool IsPlainFullPath(string path) =>
        path.Length >= 3
        && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == WinPath.Separator
        && !path.Contains('/')
        && !path.Split(WinPath.Separator).Any(part => part is "." or "..");
}
