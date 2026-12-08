using System.Text.RegularExpressions;
using ByteBough.Core.Labels;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>What's sitting in Downloads that you probably don't need. Both lists are largest first.</summary>
/// <param name="Installers">Installers for apps that are already installed, whatever their age.</param>
/// <param name="OtherOld">Everything else not opened (or, when Windows doesn't track that, not changed) since <paramref name="Cutoff"/>.</param>
/// <param name="UsesLastOpened">True when the dates are last-opened dates, false when they're last-changed dates.</param>
public sealed record OldDownloads(IReadOnlyList<ScanNode> Installers, IReadOnlyList<ScanNode> OtherOld,
    DateTime Cutoff, bool UsesLastOpened);

public static partial class OldDownloadsFinder
{
    private const int OldAfterMonths = 12;
    private const int ShortestAppWord = 3;

    private static readonly HashSet<string> InstallerExtensions =
        new([".exe", ".msi", ".msix", ".msixbundle", ".appx"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> InstallerWords = new(
        ["setup", "installer", "install", "win64", "win32", "x64", "x86", "amd64", "64bit", "32bit", "online", "offline", "web"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Only items directly inside Downloads count, files and folders alike.</summary>
    /// <param name="lastAccessTracked">Whether Windows keeps last-opened dates on this drive.</param>
    public static OldDownloads Find(ScanNode root, KnownFolders folders, IReadOnlyList<InstalledApp> apps,
        DateTime nowUtc, bool lastAccessTracked)
    {
        var cutoff = nowUtc.AddMonths(-OldAfterMonths);
        var installers = new List<ScanNode>();
        var otherOld = new List<ScanNode>();

        foreach (var item in FindFolder(root, folders.Downloads)?.Children ?? [])
        {
            // desktop.ini is how Windows names and decorates Downloads; it isn't a download.
            if (item.Kind == NodeKind.UnreadableSpace || item.Attributes.HasFlag(FileAttributes.System))
            {
                continue;
            }

            if (item.Kind == NodeKind.File && InstalledAppFor(item.Name, apps) is not null)
            {
                installers.Add(item);
            }
            else if (DateOf(item, lastAccessTracked) < cutoff)
            {
                otherOld.Add(item);
            }
        }

        return new OldDownloads(LargestFirst(installers), LargestFirst(otherOld), cutoff, lastAccessTracked);
    }

    /// <summary>
    /// The installed app an installer is for, by name: "SteamSetup.exe" is for "Steam" and
    /// "vlc-3.0.21-win64.exe" is for "VLC media player". Null when it isn't an installer or nothing matches.
    /// </summary>
    public static string? InstalledAppFor(string installerFileName, IReadOnlyList<InstalledApp> apps)
    {
        var dot = installerFileName.LastIndexOf('.');
        if (dot <= 0 || !InstallerExtensions.Contains(installerFileName[dot..]))
        {
            return null;
        }

        var name = installerFileName[..dot];
        var version = VersionNumber().Match(name);
        if (version.Success)
        {
            name = name[..version.Index];
        }

        var words = NonWordCharacters().Split(name)
            .SelectMany(piece => CamelCaseBoundary().Split(piece))
            .Where(word => word.Length > 0 && !InstallerWords.Contains(word));
        var appWord = string.Concat(words);

        if (appWord.Count(char.IsLetter) < ShortestAppWord)
        {
            return null;
        }

        return apps.FirstOrDefault(app => string.Equals(FirstWord(app.Name), appWord, StringComparison.OrdinalIgnoreCase))?.Name;
    }

    private static string FirstWord(string appName) =>
        appName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";

    /// <summary>A file's date, or for a folder the newest date of any file inside it (its own date if it has none).</summary>
    private static DateTime DateOf(ScanNode item, bool lastAccessTracked)
    {
        if (!item.IsFolder)
        {
            return FileDate(item, lastAccessTracked);
        }

        // A folder's own last-opened date changes whenever something lists it, the scan included,
        // so only the files inside say when it was last used.
        DateTime? newest = null;
        var stack = new Stack<ScanNode>();
        stack.Push(item);
        while (stack.Count > 0)
        {
            foreach (var child in stack.Pop().Children)
            {
                if (child.IsFolder)
                {
                    stack.Push(child);
                }
                else if (child.Kind == NodeKind.File)
                {
                    var date = FileDate(child, lastAccessTracked);
                    newest = newest is null || date > newest ? date : newest;
                }
            }
        }

        return newest ?? item.LastWriteUtc;
    }

    // Changing a file counts as using it, so a file opened long ago but changed recently isn't old.
    private static DateTime FileDate(ScanNode file, bool lastAccessTracked) =>
        lastAccessTracked && file.LastAccessUtc > file.LastWriteUtc ? file.LastAccessUtc : file.LastWriteUtc;

    private static ScanNode? FindFolder(ScanNode root, string path)
    {
        if (!WinPath.IsSameOrUnder(path, root.FullPath))
        {
            return null;
        }

        var node = root;
        while (!WinPath.IsSameOrUnder(node.FullPath, path))
        {
            node = node.Children.FirstOrDefault(c => c.IsFolder && WinPath.IsSameOrUnder(path, c.FullPath));
            if (node is null)
            {
                return null;
            }
        }

        return node;
    }

    private static List<ScanNode> LargestFirst(List<ScanNode> items) =>
        items.OrderByDescending(n => n.SizeOnDisk).ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();

    // A version number starts with a digit (or "v" and a digit) that doesn't follow a letter or digit,
    // so "vlc-3.0.21" cuts at "3" but "win64" and "x64" stay whole.
    [GeneratedRegex(@"(?<![\p{L}\p{N}])v?\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VersionNumber();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NonWordCharacters();

    // "SteamSetup" -> "Steam", "Setup".
    [GeneratedRegex(@"(?<=\p{Ll})(?=\p{Lu})")]
    private static partial Regex CamelCaseBoundary();
}
