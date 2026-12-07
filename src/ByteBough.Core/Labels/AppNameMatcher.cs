using System.Text;
using System.Text.RegularExpressions;

namespace ByteBough.Core.Labels;

/// <summary>
/// Matches folder names (like AppData\Roaming\XyzEditor) to installed apps ("Xyz Editor 2.3 (64-bit)")
/// by reducing both to a bare, lower-case name.
/// </summary>
public static partial class AppNameMatcher
{
    /// <summary>Normalized names shorter than this are too vague to match ("x", "go").</summary>
    private const int MinimumLength = 3;

    private static readonly HashSet<string> NoiseWords = new(StringComparer.Ordinal)
    {
        "x64", "x86", "amd64", "arm64", "64bit", "32bit", "bit",
    };

    private static readonly HashSet<string> CompanyWords = new(StringComparer.Ordinal)
    {
        "inc", "corp", "corporation", "llc", "ltd", "limited", "gmbh", "co", "sro", "sa", "ag", "bv", "plc", "company",
    };

    /// <summary>"Xyz Editor 2.3 (64-bit)" → "xyzeditor": no brackets, versions, CPU words, spaces or punctuation.</summary>
    public static string Normalize(string name) => Join(Words(name, dropCompanyWords: false));

    /// <summary>Like <see cref="Normalize"/>, and also drops company words: "Google LLC" → "google".</summary>
    public static string NormalizePublisher(string publisher) => Join(Words(publisher, dropCompanyWords: true));

    /// <summary>The app whose normalized name equals the folder's, or null.</summary>
    public static InstalledApp? Match(string folderName, IReadOnlyList<InstalledApp> apps)
    {
        var name = Normalize(folderName);
        if (name.Length < MinimumLength)
        {
            return null;
        }

        return apps.FirstOrDefault(app => Normalize(app.Name) == name);
    }

    /// <summary>
    /// Matches a folder inside a publisher's folder (Local\Google\Chrome) against that publisher's apps.
    /// Part of the name is enough here, because the publisher already narrowed the choice.
    /// </summary>
    public static InstalledApp? MatchWithin(string folderName, IReadOnlyList<InstalledApp> publisherApps)
    {
        var name = Normalize(folderName);
        if (name.Length < MinimumLength)
        {
            return null;
        }

        InstalledApp? best = null;
        var bestLength = int.MaxValue;
        foreach (var app in publisherApps)
        {
            var appName = Normalize(app.Name);
            if (appName == name)
            {
                return app;
            }

            if (appName.Length >= MinimumLength && (appName.Contains(name, StringComparison.Ordinal) || name.Contains(appName, StringComparison.Ordinal))
                && appName.Length < bestLength)
            {
                best = app;
                bestLength = appName.Length;
            }
        }

        return best;
    }

    /// <summary>A name for chips: "Xyz Editor 2.3 (64-bit)" → "Xyz Editor".</summary>
    public static string ShortName(string appName)
    {
        var words = BracketedNote().Replace(appName, " ").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 1 && (VersionWord().IsMatch(words[^1]) || NoiseWords.Contains(Clean(words[^1]))))
        {
            words.RemoveAt(words.Count - 1);
        }

        var shortName = string.Join(' ', words).TrimEnd(',', '-');
        return shortName.Length > 0 ? shortName : appName.Trim();
    }

    /// <summary>"Google LLC" → "Google": drops trailing company words for display.</summary>
    public static string ShortPublisher(string publisher)
    {
        var words = publisher.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 1 && CompanyWords.Contains(Clean(words[^1])))
        {
            words.RemoveAt(words.Count - 1);
        }

        return string.Join(' ', words).TrimEnd(',', '.');
    }

    private static IEnumerable<string> Words(string name, bool dropCompanyWords)
    {
        foreach (var raw in BracketedNote().Replace(name, " ").Split([' ', '\t', '_'], StringSplitOptions.RemoveEmptyEntries))
        {
            var word = Clean(raw);
            if (word.Length == 0 || word.All(char.IsAsciiDigit) || IsVersion(word) || NoiseWords.Contains(word)
                || (dropCompanyWords && CompanyWords.Contains(word)))
            {
                continue;
            }

            // "python312" → "python": a version stuck to the end of a name.
            var trimmed = word.TrimEnd("0123456789".ToCharArray());
            yield return trimmed.Length > 0 ? trimmed : word;
        }
    }

    /// <summary>Lower case, letters and digits only.</summary>
    private static string Clean(string word)
    {
        var builder = new StringBuilder(word.Length);
        foreach (var c in word)
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString();
    }

    private static bool IsVersion(string cleanWord) =>
        cleanWord.Length > 1 && cleanWord[0] == 'v' && cleanWord.Skip(1).All(char.IsAsciiDigit);

    private static string Join(IEnumerable<string> words) => string.Concat(words);

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]")]
    private static partial Regex BracketedNote();

    [GeneratedRegex(@"^v?\d+([.\-]\d+)*[a-z]?$", RegexOptions.IgnoreCase)]
    private static partial Regex VersionWord();
}
