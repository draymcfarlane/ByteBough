using System.Text.Json;
using System.Text.RegularExpressions;

namespace ByteBough.Core.Labels;

/// <summary>
/// The labeling rules, loaded from rules.json. Rules are data rather than code so a later version can
/// download updated rules without a new app release.
/// </summary>
public sealed partial class RuleSet
{
    /// <summary>Tokens a pattern may use. Each stands for a folder from <see cref="KnownFolders"/>, or any drive.</summary>
    public static readonly IReadOnlySet<string> Tokens = new HashSet<string>(StringComparer.Ordinal)
    {
        "{SystemDrive}", "{Windows}", "{ProgramFiles}", "{ProgramFilesX86}", "{ProgramData}", "{UserProfile}",
        "{RoamingAppData}", "{LocalAppData}", "{LocalLowAppData}", "{Downloads}", "{AnyDrive}",
    };

    private RuleSet(int version, IReadOnlyList<PathRule> rules)
    {
        Version = version;
        Rules = rules;
    }

    public int Version { get; }

    public IReadOnlyList<PathRule> Rules { get; }

    /// <summary>The rules shipped inside the app.</summary>
    public static RuleSet LoadBuiltIn()
    {
        using var stream = typeof(RuleSet).Assembly.GetManifestResourceStream("ByteBough.Core.Labels.rules.json")
            ?? throw new InvalidOperationException("The built-in rules.json is missing from ByteBough.Core.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>Reads rules.json. Throws <see cref="InvalidDataException"/> naming the rule that's wrong.</summary>
    public static RuleSet Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"rules.json isn't valid JSON: {e.Message}", e);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("version", out var versionElement) || !versionElement.TryGetInt32(out var version) || version < 1
                || !root.TryGetProperty("rules", out var rulesElement) || rulesElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("rules.json needs a \"version\" number (1 or more) and a \"rules\" list.");
            }

            var rules = new List<PathRule>();
            var position = 0;
            foreach (var element in rulesElement.EnumerateArray())
            {
                position++;
                rules.Add(ParseRule(element, position));
            }

            var duplicate = rules.GroupBy(r => r.Id, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
            if (duplicate is not null)
            {
                throw new InvalidDataException($"Rule '{duplicate.Key}' appears more than once.");
            }

            return new RuleSet(version, rules);
        }
    }

    private static PathRule ParseRule(JsonElement element, int position)
    {
        var id = element.ValueKind == JsonValueKind.Object ? GetString(element, "id") : null;
        var name = id is null ? $"Rule #{position}" : $"Rule '{id}'";
        if (id is null)
        {
            throw new InvalidDataException($"{name} has no \"id\".");
        }

        string Require(string property) =>
            GetString(element, property) ?? throw new InvalidDataException($"{name} has no \"{property}\".");

        var kindText = Require("kind");
        if (!Enum.TryParse<LabelKind>(kindText, ignoreCase: false, out var kind) || !Enum.IsDefined(kind)
            || kind is LabelKind.Drive or LabelKind.Unknown or LabelKind.Duplicate or LabelKind.LikelyVersion or LabelKind.OldDownload)
        {
            throw new InvalidDataException($"{name} has an unknown kind \"{kindText}\".");
        }

        var pattern = Require("pattern");
        foreach (Match token in TokenPattern().Matches(pattern))
        {
            if (!Tokens.Contains(token.Value))
            {
                throw new InvalidDataException($"{name} uses an unknown token {token.Value}.");
            }
        }

        var chip = Require("chip");
        var reason = Require("reason");

        // Suggestions lists caches and temp files by name.
        var ruleName = kind is LabelKind.Cache or LabelKind.Temp ? Require("name") : GetString(element, "name");
        return new PathRule(id, kind, pattern, chip, reason, ruleName, GetString(element, "note"));
    }

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex TokenPattern();
}
