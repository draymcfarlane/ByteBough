using System.Text.RegularExpressions;

namespace ByteBough.Core.Updates;

/// <summary>Turns GitHub's release notes (Markdown) into plain text the update dialog can show as is.</summary>
public static partial class ReleaseNotesText
{
    public static string ToPlainText(string markdown)
    {
        var text = HtmlComment().Replace(markdown.ReplaceLineEndings("\n"), "");
        var lines = text.Split('\n').Select(CleanLine);

        // Runs of blank lines become one blank line.
        var kept = new List<string>();
        foreach (var line in lines)
        {
            if (line.Length == 0 && (kept.Count == 0 || kept[^1].Length == 0))
            {
                continue;
            }

            kept.Add(line);
        }

        return string.Join('\n', kept).Trim();
    }

    private static string CleanLine(string line)
    {
        line = Heading().Replace(line, "");
        line = Bullet().Replace(line, "• ");
        line = Bold().Replace(line, "$1");
        line = Link().Replace(line, "$1");
        line = Code().Replace(line, "$1");
        return line.TrimEnd();
    }

    [GeneratedRegex(@"<!--.*?-->\n?", RegexOptions.Singleline)]
    private static partial Regex HtmlComment();

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^\s*[*-]\s+")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex Bold();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)\s]+\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex Code();
}
