using System.Text.RegularExpressions;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>
/// Finds files that look like versions of one file ("report_v1.docx" … "report_v13.docx") by their
/// names alone. It's a guess, so the suggestion asks the user to check before removing anything.
/// </summary>
public static partial class VersionGrouper
{
    private const int ShortestBase = 2;
    private static readonly char[] Separators = [' ', '_', '-', '.'];

    /// <summary>
    /// The name with its version markers taken off, lower-cased and with its extension kept:
    /// "Resume_FINAL_real.pdf" and "Resume_final2.pdf" are both "resume.pdf".
    /// </summary>
    public static string BaseName(string fileName)
    {
        var (stem, extension) = Split(fileName);
        return stem + extension;
    }

    /// <summary>Groups of 2 or more Your files in the same folder, the ones that free the most space first.</summary>
    public static IReadOnlyList<VersionGroup> Find(ScanNode root)
    {
        var groups = new List<VersionGroup>();
        var stack = new Stack<ScanNode>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var folder = stack.Pop();
            var files = new List<ScanNode>();

            foreach (var child in folder.Children)
            {
                if (child.IsFolder)
                {
                    stack.Push(child);
                }
                else if (child.Kind == NodeKind.File && SuggestionNodes.IsYourFile(child) && !CloudFiles.IsOnlineOnly(child))
                {
                    files.Add(child);
                }
            }

            foreach (var sameBase in files.GroupBy(f => Split(f.Name)))
            {
                if (sameBase.Key.Stem.Length < ShortestBase || sameBase.Count() < 2)
                {
                    continue;
                }

                var oldestFirst = sameBase
                    .OrderBy(f => f.LastWriteUtc)
                    .ThenBy(f => f.Name, StringComparer.Ordinal)
                    .ToList();
                groups.Add(new VersionGroup(folder.FullPath, oldestFirst[^1], oldestFirst[..^1]));
            }
        }

        return groups
            .OrderByDescending(g => g.BytesSaved)
            .ThenBy(g => g.Folder, StringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.Newest.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static (string Stem, string Extension) Split(string fileName)
    {
        var name = fileName.ToLowerInvariant();
        var dot = name.LastIndexOf('.');
        var (stem, extension) = dot > 0 ? (name[..dot], name[dot..]) : (name, "");

        while (true)
        {
            var match = TrailingMarker().Match(stem);
            if (!match.Success)
            {
                break;
            }

            stem = stem[..match.Index].TrimEnd(Separators);
        }

        return (stem.TrimEnd(Separators), extension); // the start stays: "_tsc" isn't a version of "tsc"
    }

    // One version marker at the end of a name: "_v12", "(1)", "- Copy", "final2", "_real", or a date
    // (2026-01-05, 20260105, 2026_01_05, 05-01-2026). Words need a separator before them, or must be
    // the whole name, so "photocopy" and "semifinal" stay as they are.
    [GeneratedRegex(
        @"(?:\s*\(\d+\)|(?:^|[\s_-])(?:v\d+|copy|final\d*|real|(?:19|20)\d{2}[-_]\d{2}[-_]\d{2}|(?:19|20)\d{2}(?:0[1-9]|1[0-2])(?:0[1-9]|[12]\d|3[01])|\d{2}-\d{2}-(?:19|20)\d{2}))$",
        RegexOptions.CultureInvariant)]
    private static partial Regex TrailingMarker();
}
