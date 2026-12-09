using System.Globalization;
using ByteBough.Core.Explorer;
using ByteBough.Core.Formatting;
using ByteBough.Core.Labels;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Suggestions;

/// <summary>
/// Builds the Suggestions page from a finished scan: the groups, the design's wording for each row,
/// and the Explorer label each suggested file of yours gets.
/// </summary>
public static class SuggestionsBuilder
{
    public const int LargestFilesShown = 20;
    public const long LargestFileMinimum = 100L * 1_048_576;
    public const int TempOldAfterDays = 7;

    private const int RemovalPlacesNamed = 2;
    private const int InstallersNamed = 2;

    public static SuggestionsResult Build(ScanNode root, SuggestionInputs inputs)
    {
        var labels = new Dictionary<ScanNode, Label>(ReferenceEqualityComparer.Instance);
        var groups = new List<SuggestionGroup>();
        var verb = inputs.LastAccessTracked ? "opened" : "changed";

        // What a row keeps (the copy a Duplicates row keeps, the newest of each version group) and the folders
        // holding it. No other group offers these: ticking both rows would otherwise remove what one says it keeps.
        var kept = new HashSet<ScanNode>(ReferenceEqualityComparer.Instance);
        var versions = VersionGrouper.Find(root);
        foreach (var group in versions)
        {
            Keep(kept, group.Newest);
        }

        // Labels go on in this order and the first one wins: a duplicate is the surest call.
        AddGroup(groups, SuggestionKind.SafeCaches, "Safe caches", "Apps rebuild these when needed", SafeCaches(root, inputs));
        if (inputs.Duplicates is { } duplicates)
        {
            AddGroup(groups, SuggestionKind.Duplicates, "Duplicates", "Exact copies, matched by file contents",
                Duplicates(duplicates, inputs.Folders, labels, kept));
        }

        AddGroup(groups, SuggestionKind.LikelyVersions, "Likely versions", "Guessed from names and dates. Check before removing",
            LikelyVersions(versions, inputs.NowUtc, labels, kept));
        AddGroup(groups, SuggestionKind.OldDownloads, "Old downloads", $"In Downloads and not {verb} in over a year",
            OldDownloads(root, inputs, verb, labels, kept));

        var suggested = groups.SelectMany(g => g.Items).SelectMany(i => i.Nodes).ToList();
        var couldFree = SuggestionNodes.SizeOf(suggested);

        AddGroup(groups, SuggestionKind.LargestFiles, "Largest files", "Your biggest files. Only you know if you still need them",
            LargestFiles(root, suggested, kept));

        return new SuggestionsResult(root, groups, couldFree, labels);
    }

    private static List<SuggestionItem> SafeCaches(ScanNode root, SuggestionInputs inputs)
    {
        // The top folder each cache or temp rule matched. What's inside has the same label.
        var found = new List<ScanNode>();
        var stack = new Stack<ScanNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node.Label.Kind is LabelKind.Cache or LabelKind.Temp && node.Label.Rule?.Name is not null)
            {
                found.Add(node);
                continue;
            }

            if (node.Label.Kind == LabelKind.System)
            {
                continue; // nothing inside a System folder is ever suggested
            }

            foreach (var child in node.Children)
            {
                if (child.IsFolder)
                {
                    stack.Push(child);
                }
            }
        }

        var items = new List<SuggestionItem>();
        var tempCutoff = inputs.NowUtc.AddDays(-TempOldAfterDays);

        // Rules with one name (Chrome's three caches, in every Chrome profile) make one row.
        foreach (var sameName in found.GroupBy(n => n.Label.Rule!.Name!, StringComparer.Ordinal))
        {
            var first = sameName.First();
            var rule = first.Label.Rule!;
            List<ScanNode> nodes;
            string detail;

            if (first.Label.Kind == LabelKind.Temp)
            {
                // Only what's been left alone for a week: newer temp files may belong to something running.
                nodes = Selectable(sameName
                    .SelectMany(temp => temp.IsFolder ? temp.Children : [temp])
                    .Where(item => item.Kind != NodeKind.UnreadableSpace
                        && SuggestionNodes.NewestDate(item, inputs.LastAccessTracked) < tempCutoff));
                detail = $"{first.FullPath} · older than {TempOldAfterDays} days";
            }
            else
            {
                nodes = Selectable(sameName);
                detail = rule.Note ?? (nodes.Count > 1 ? $"{nodes[0].FullPath} and {nodes.Count - 1} more" : first.FullPath);
            }

            if (nodes.Count > 0)
            {
                items.Add(new SuggestionItem(rule.Name!, detail, nodes, SuggestionNodes.SizeOf(nodes)));
            }
        }

        return LargestFirst(items);
    }

    private static List<SuggestionItem> Duplicates(IReadOnlyList<DuplicateGroup> groups, KnownFolders folders,
        Dictionary<ScanNode, Label> labels, HashSet<ScanNode> kept)
    {
        var items = new List<SuggestionItem>();
        foreach (var group in groups)
        {
            // A copy may be the newest of a version group: removing it is fine, since the kept copy has the same contents.
            var nodes = Selectable(group.Remove);
            if (nodes.Count == 0)
            {
                continue;
            }

            var keep = group.Keep;
            var byFolder = nodes.GroupBy(n => FolderOf(n), StringComparer.OrdinalIgnoreCase).ToList();

            // "Keeping Pictures\2026 · removing 2 copies in Downloads" when every folder holds several copies;
            // otherwise each copy is named: "Keeping Downloads\a.iso · removing Desktop\a (1).iso".
            var keptText = Relative(byFolder.All(f => f.Count() > 1) ? FolderOf(keep) : keep.FullPath, folders);
            var places = byFolder
                .Select(f => f.Count() == 1 ? Relative(f.Single().FullPath, folders) : $"{f.Count()} copies in {Relative(f.Key, folders)}")
                .ToList();
            var removing = places.Count > RemovalPlacesNamed
                ? $"{string.Join(", ", places.Take(RemovalPlacesNamed))} and {places.Count - RemovalPlacesNamed} more"
                : string.Join(", ", places);

            items.Add(new SuggestionItem($"{keep.Name} ({nodes.Count + 1} copies)", $"Keeping {keptText} · removing {removing}",
                nodes, SuggestionNodes.SizeOf(nodes), CopiesOf: keep.Name) { Keep = keep });
            Keep(kept, keep);

            var reason = $"Same contents as {Relative(keep.FullPath, folders)}, which is kept.";
            foreach (var node in nodes)
            {
                Relabel(labels, node, LabelKind.Duplicate, "Duplicate", reason);
            }
        }

        return LargestFirst(items);
    }

    private static List<SuggestionItem> LikelyVersions(IReadOnlyList<VersionGroup> versions, DateTime nowUtc,
        Dictionary<ScanNode, Label> labels, HashSet<ScanNode> kept)
    {
        var items = new List<SuggestionItem>();
        foreach (var group in versions)
        {
            var nodes = Selectable(group.Older.Where(n => !kept.Contains(n)));
            if (nodes.Count == 0)
            {
                continue;
            }

            var title = nodes.Count switch
            {
                1 => nodes[0].Name,
                2 => $"{nodes[0].Name}, {nodes[1].Name}",
                _ => $"{nodes[0].Name} … {nodes[^1].Name}",
            };
            var newest = group.Newest;
            items.Add(new SuggestionItem(title, $"Keeping the newest: {newest.Name} ({ShortDate(newest.LastWriteUtc, nowUtc)})",
                nodes, SuggestionNodes.SizeOf(nodes)));

            var reason = $"Looks like an older version of {newest.Name}.";
            foreach (var node in nodes)
            {
                Relabel(labels, node, LabelKind.LikelyVersion, "Likely version", reason);
            }
        }

        return LargestFirst(items);
    }

    private static List<SuggestionItem> OldDownloads(ScanNode root, SuggestionInputs inputs, string verb,
        Dictionary<ScanNode, Label> labels, HashSet<ScanNode> kept)
    {
        var old = OldDownloadsFinder.Find(root, inputs.Folders, inputs.Apps, inputs.NowUtc, inputs.LastAccessTracked);
        var items = new List<SuggestionItem>();

        var installers = Selectable(old.Installers.Where(n => !kept.Contains(n)));
        if (installers.Count > 0)
        {
            var title = installers.Count == 1
                ? "1 installer for an app you already have"
                : $"{CountFormat.Full(installers.Count)} installers for apps you already have";
            var detail = "e.g. " + string.Join(", ", installers.Take(InstallersNamed).Select(n => n.Name));
            items.Add(new SuggestionItem(title, detail, installers, SuggestionNodes.SizeOf(installers)));

            foreach (var node in installers)
            {
                var app = OldDownloadsFinder.InstalledAppFor(node.Name, inputs.Apps) is { } name ? AppNameMatcher.ShortName(name) : "an app";
                Relabel(labels, node, LabelKind.OldDownload, "Old download", $"Installer for {app}, which is already installed.");
            }
        }

        var other = Selectable(old.OtherOld.Where(n => !kept.Contains(n)));
        if (other.Count > 0)
        {
            var count = $"{CountFormat.Full(other.Count)} {(installers.Count > 0 ? "other " : "")}{(other.Count == 1 ? "file" : "files")}";
            var month = MonthYear(old.Cutoff);
            items.Add(new SuggestionItem(count, $"Last {verb} before {month} · review in Explorer", other, SuggestionNodes.SizeOf(other)));

            var reason = $"In Downloads and not {verb} since before {month}.";
            foreach (var node in other)
            {
                Relabel(labels, node, LabelKind.OldDownload, "Old download", reason);
            }
        }

        return items;
    }

    private static List<SuggestionItem> LargestFiles(ScanNode root, IReadOnlyList<ScanNode> suggested, HashSet<ScanNode> kept)
    {
        var alreadySuggested = new HashSet<ScanNode>(suggested, ReferenceEqualityComparer.Instance);
        var files = new List<ScanNode>();
        var stack = new Stack<ScanNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            foreach (var child in stack.Pop().Children)
            {
                if (child.IsFolder)
                {
                    if (child.Label.Kind != LabelKind.System)
                    {
                        stack.Push(child);
                    }
                }
                else if (child.Kind == NodeKind.File && child.SizeOnDisk >= LargestFileMinimum && SuggestionNodes.IsYourFile(child)
                    && Selection.CanSelect(child)
                    && !alreadySuggested.Contains(child) && !SuggestionNodes.HasAncestorIn(child, alreadySuggested)
                    && !kept.Contains(child))
                {
                    files.Add(child);
                }
            }
        }

        return files
            .OrderByDescending(f => f.SizeOnDisk)
            .ThenBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase)
            .Take(LargestFilesShown)
            .Select(f => new SuggestionItem(f.Name, FolderOf(f), [f], f.SizeOnDisk))
            .ToList();
    }

    private static void AddGroup(List<SuggestionGroup> groups, SuggestionKind kind, string chip, string description,
        List<SuggestionItem> items)
    {
        if (items.Count > 0)
        {
            groups.Add(new SuggestionGroup(kind, chip, description, items, SuggestionNodes.SizeOf(items.SelectMany(i => i.Nodes))));
        }
    }

    /// <summary>Drops anything that can't be ticked, so System items never show up.</summary>
    private static List<ScanNode> Selectable(IEnumerable<ScanNode> nodes) => nodes.Where(Selection.CanSelect).ToList();

    /// <summary>Marks <paramref name="node"/> and the folders holding it as kept.</summary>
    private static void Keep(HashSet<ScanNode> kept, ScanNode node)
    {
        for (var n = node; n is not null; n = n.Parent)
        {
            kept.Add(n);
        }
    }

    private static void Relabel(Dictionary<ScanNode, Label> labels, ScanNode node, LabelKind kind, string chip, string reason)
    {
        // Only your own files are relabeled: a cache or an app's files keep the label that says what they are.
        if (SuggestionNodes.IsYourFile(node))
        {
            labels.TryAdd(node, new Label(kind, chip, reason, Selectable: true));
        }
    }

    private static List<SuggestionItem> LargestFirst(List<SuggestionItem> items) =>
        items.OrderByDescending(i => i.Size).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase).ToList();

    private static string FolderOf(ScanNode node) => node.Parent?.FullPath ?? WinPath.GetParent(node.FullPath) ?? node.FullPath;

    /// <summary>A path inside your user folder without the user folder: "Downloads\a.iso". Others stay whole.</summary>
    private static string Relative(string path, KnownFolders folders)
    {
        var profile = folders.UserProfile.TrimEnd(WinPath.Separator);
        return path.Length > profile.Length + 1 && WinPath.IsSameOrUnder(path, profile) ? path[(profile.Length + 1)..] : path;
    }

    /// <summary>"Nov 30", or "Nov 30, 2023" when it isn't this year.</summary>
    private static string ShortDate(DateTime utc, DateTime nowUtc)
    {
        var local = utc.ToLocalTime();
        var format = local.Year == nowUtc.ToLocalTime().Year ? "MMM d" : "MMM d, yyyy";
        return local.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The month to say "before": the cutoff's month if it starts the month, otherwise the next one, so
    /// "before Dec 2025" is true of everything older than a Nov 20, 2025 cutoff.
    /// </summary>
    private static string MonthYear(DateTime cutoff)
    {
        var month = new DateTime(cutoff.Year, cutoff.Month, 1, 0, 0, 0, cutoff.Kind);
        return (month < cutoff ? month.AddMonths(1) : month).ToString("MMM yyyy", CultureInfo.InvariantCulture);
    }
}
