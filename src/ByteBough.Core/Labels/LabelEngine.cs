using System.IO.Enumeration;
using ByteBough.Core.Paths;
using ByteBough.Core.Scanning;

namespace ByteBough.Core.Labels;

/// <summary>
/// Decides each item's label (System, App-owned, Cache, Your files...) and the reason shown with it.
/// </summary>
/// <remarks>
/// The walker calls <see cref="LabelFor"/> once per item, parent first, from several threads at once.
/// Everything is prepared in the constructor and only read afterwards, so it's thread-safe, and most
/// items are decided from their parent's label and their own name without building a full path.
/// </remarks>
public sealed class LabelEngine : ILabeler
{
    // Safety: a drive, your user folder and Windows' own folders (Downloads, AppData...) can't be ticked as a
    // whole. Removing one would break Windows or apps. What's inside them can still be ticked.
    private const string WindowsFolderReason = "Windows uses this folder. You can tick what's inside it.";

    private static readonly Label DriveLabel = new(LabelKind.Drive, "Drive",
        "Everything on this drive. You can tick what's inside it.", Selectable: false);

    private static readonly Label SystemRootFileLabel = new(LabelKind.System, "System",
        "An item Windows marks as part of the system, in the drive's top folder. Windows needs it.", Selectable: false);

    private static readonly Label YourFilesLabel = new(LabelKind.YourFiles, "Your files",
        "Your own files. Only you know whether you still need them.", Selectable: true);

    private static readonly Label UnknownLabel = new(LabelKind.Unknown, "Unknown",
        "ByteBough doesn't recognize this. Find out what it's for before you remove it.", Selectable: true);

    private static readonly Label OtherAccountLabel = new(LabelKind.OtherAccount, "Another account's files",
        "Belongs to another account on this PC, so ByteBough leaves it alone.", Selectable: false);

    private static readonly Label UnclaimedAppFilesLabel = new(LabelKind.AppOwned, "App files",
        "No installed app claims this folder. It may be left over from an app you removed, or shared by other apps.", Selectable: true);

    private static readonly Label UnmatchedAppDataLabel = new(LabelKind.AppData, "App data",
        "Data an app keeps here. ByteBough couldn't tell which app; removing it may reset that app.", Selectable: true);

    private static readonly Label MarkedAsYoursLabel = new(LabelKind.YourFiles, "Your files",
        "You marked this folder as yours.", Selectable: true);

    // Container labels: a folder's children don't inherit them; each child is decided on its own.
    private readonly Label _programFilesLabel = new(LabelKind.InstalledApps, "Installed apps",
        "Where apps are installed. Remove apps in Settings > Apps so they're uninstalled properly.", Selectable: true);

    private readonly Label _appDataRootLabel = new(LabelKind.AppData, "App data",
        "Where apps keep settings, caches and other data for your account. " + WindowsFolderReason, Selectable: false) { Protected = true };

    private readonly Label _appDataFolderLabel = new(LabelKind.AppData, "App data",
        "Where apps keep settings, caches and other data for your account. " + WindowsFolderReason, Selectable: false) { Protected = true };

    private readonly Label _windowsFolderLabel = new(LabelKind.YourFiles, "Your files", WindowsFolderReason, Selectable: false) { Protected = true };

    private readonly Label _programDataLabel = new(LabelKind.AppData, "App data",
        "Where apps keep data for every account on this PC.", Selectable: true);

    private readonly Label _usersLabel;

    private readonly KnownFolders _folders;

    // Folders in Users that aren't another account: yours, the shared ones, and the template Windows copies for new accounts.
    private readonly HashSet<string> _notOtherAccounts;
    private readonly HashSet<Label> _containers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, Label> _containersByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _containerNames = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, List<ResolvedRule>> _rulesByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ResolvedRule> _rulesWithWildcardName = [];

    private readonly Dictionary<string, List<(string Folder, Label Label)>> _installFoldersByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Label> _programFilesFoldersHoldingApps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Label> _appDataLabelsByAppName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Label> _appDataLabelsByNormalizedName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Label> _publisherFolderLabels = new(StringComparer.Ordinal);
    private readonly Dictionary<Label, PublisherApps> _publisherAppsByLabel = new(ReferenceEqualityComparer.Instance);

    // Folders you marked as yours (Settings → Labels), trimmed of a trailing '\', and their last names for a quick check.
    private readonly HashSet<string> _markedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _markedNames = new(StringComparer.OrdinalIgnoreCase);

    // Drives, Users and Windows' own folders keep their label inside a marked folder. Each gets a copy here (equal, but a
    // different object), so a folder's label also says "inside a marked folder" and the folders in it are yours too.
    private readonly Dictionary<Label, Label> _keptInsideMarked = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Label> _insideMarked = new(ReferenceEqualityComparer.Instance);

    public LabelEngine(RuleSet rules, KnownFolders folders, IReadOnlyList<InstalledApp> apps,
        IReadOnlyList<string>? mineFolders = null)
    {
        _folders = folders;
        _notOtherAccounts = new(StringComparer.OrdinalIgnoreCase)
        {
            WinPath.GetName(folders.UserProfile), "Public", "Default", "Default User", "All Users",
        };
        _usersLabel = new Label(LabelKind.YourFiles, "Users",
            $"Files for each account on this PC. Yours are in {WinPath.GetName(folders.UserProfile)}.", Selectable: true);

        AddContainers();
        AddMarkedFolders(mineFolders ?? []);
        AddRules(rules);
        AddApps(apps);
    }

    public Label LabelFor(ScanNode node)
    {
        // A scan can start inside a folder (C:\Users\you\AppData\Roaming\XyzEditor). Label the folders
        // above it first, so it gets the same label it would get in a whole-drive scan.
        if (node.Parent is null && !WinPath.IsDriveRoot(node.Name)
            && WinPath.GetParent(node.Name) is { } parentPath && LabeledChain(parentPath) is { } parent)
        {
            return Decide(new ScanNode(WinPath.GetName(node.Name), parent, node.Kind, node.Attributes, node.LastWriteUtc,
                node.LastAccessUtc));
        }

        return Decide(node);
    }

    private Label Decide(ScanNode node)
    {
        var parent = node.Parent;

        // 1. Everything inside a System folder is System, and everything in another account's folder is theirs.
        if (parent?.Label.Kind is LabelKind.System or LabelKind.OtherAccount)
        {
            return parent.Label;
        }

        // 2. A file or folder with the System attribute in a drive's top folder, such as BOOTNXT or the
        //    "Documents and Settings" junction. (desktop.ini deeper down isn't System.)
        if (node.Kind != NodeKind.UnreadableSpace && node.Attributes.HasFlag(FileAttributes.System)
            && parent is { Parent: null } && WinPath.IsDriveRoot(parent.Name))
        {
            return SystemRootFileLabel;
        }

        // 2b. Another account's folder, directly in Users. Decided before any rule, so even its caches and temp
        //     files stay theirs: ByteBough never suggests or cleans up another person's files.
        if (node.Kind == NodeKind.Folder && parent is not null && IsLabel(parent.Label, _usersLabel)
            && !_notOtherAccounts.Contains(node.Name))
        {
            return OtherAccountLabel;
        }

        // 2c. A folder you marked as yours, and everything in it, is Your files, so no rule calls it a cache or app files.
        //     System items keep their label. So do drives and Windows' own folders, which still can't be ticked as a
        //     whole; what's inside them is yours.
        if (_insideMarked.Count > 0 && IsMarkedOrInsideMarked(node))
        {
            if (MatchRule(node) is { Kind: LabelKind.System } systemLabel)
            {
                return systemLabel;
            }

            return MatchContainer(node) is { } container && _keptInsideMarked.TryGetValue(container, out var kept)
                ? kept
                : MarkedAsYoursLabel;
        }

        // 3. A rule from rules.json matches this item's own path. The most specific rule wins.
        if (MatchRule(node) is { } ruleLabel)
        {
            return ruleLabel;
        }

        // 4. An installed app's folder (exact path). Its contents inherit the label (step 7), so a cache
        //    rule deeper inside it, like Steam's shader cache, still wins for that folder and everything in it.
        if (MatchInstallFolder(node) is { } appLabel)
        {
            return appLabel;
        }

        // 5. A folder in Roaming, Local, LocalLow or ProgramData: match it to an app by name, then by publisher.
        if (parent is not null)
        {
            if (ReferenceEquals(parent.Label, _appDataFolderLabel) || ReferenceEquals(parent.Label, _programDataLabel))
            {
                return LabelAppDataFolder(node.Name);
            }

            if (_publisherAppsByLabel.TryGetValue(parent.Label, out var publisher))
            {
                return AppNameMatcher.MatchWithin(node.Name, publisher.Apps) is { } app
                    ? _appDataLabelsByAppName[app.Name]
                    : publisher.ContentsLabel;
            }
        }

        // 6. Containers: drive roots, Program Files, AppData and its folders, ProgramData, Users.
        if (MatchContainer(node) is { } containerLabel)
        {
            return containerLabel;
        }

        if (parent is not null && ReferenceEquals(parent.Label, _programFilesLabel))
        {
            return _programFilesFoldersHoldingApps.TryGetValue(node.FullPath, out var holder) ? holder : UnclaimedAppFilesLabel;
        }

        // 7. Otherwise, the same label as the folder it's in.
        if (parent is not null && !_containers.Contains(parent.Label))
        {
            return parent.Label;
        }

        // 8. Your profile and other drives hold your files; anything else on the system drive is unknown.
        var path = node.FullPath;
        return WinPath.IsSameOrUnder(path, _folders.UserProfile) || !WinPath.IsSameOrUnder(path, _folders.SystemDrive)
            ? YourFilesLabel
            : UnknownLabel;
    }

    /// <summary>Builds and labels the folders from the drive root down to <paramref name="path"/>. Null for network paths.</summary>
    private ScanNode? LabeledChain(string path)
    {
        var names = path.Split(WinPath.Separator, StringSplitOptions.RemoveEmptyEntries);
        if (names.Length == 0 || !WinPath.IsDriveRoot(names[0]))
        {
            return null;
        }

        var node = new ScanNode(names[0] + WinPath.Separator, parent: null, NodeKind.Folder, FileAttributes.Directory, default);
        node.Label = Decide(node);
        foreach (var name in names.Skip(1))
        {
            node = new ScanNode(name, node, NodeKind.Folder, FileAttributes.Directory, default);
            node.Label = Decide(node);
        }

        return node;
    }

    /// <summary>True for <paramref name="original"/> and for its copy kept inside a marked folder.</summary>
    private bool IsLabel(Label label, Label original) =>
        ReferenceEquals(label, original)
        || (_keptInsideMarked.TryGetValue(original, out var kept) && ReferenceEquals(label, kept));

    private bool IsMarkedOrInsideMarked(ScanNode node)
    {
        if (node.Parent is { } parent && _insideMarked.Contains(parent.Label))
        {
            return true;
        }

        // A drive root's name is "D:\"; marked paths are kept without the trailing '\'.
        return _markedNames.Contains(node.Name.TrimEnd(WinPath.Separator))
            && _markedPaths.Contains(node.FullPath.TrimEnd(WinPath.Separator));
    }

    private Label? MatchRule(ScanNode node)
    {
        _rulesByName.TryGetValue(node.Name, out var byName);
        List<ResolvedRule>? byWildcard = null;
        foreach (var rule in _rulesWithWildcardName)
        {
            if (FileSystemName.MatchesSimpleExpression(rule.Segments[^1], node.Name, ignoreCase: true))
            {
                (byWildcard ??= []).Add(rule);
            }
        }

        if (byName is null && byWildcard is null)
        {
            return null; // the common case: no rule ends in this name, so no full path is needed
        }

        var segments = node.FullPath.Split(WinPath.Separator, StringSplitOptions.RemoveEmptyEntries);
        ResolvedRule? best = null;
        foreach (var rule in (byName ?? []).Concat(byWildcard ?? []))
        {
            if ((best is null || rule.Specificity > best.Specificity) && rule.Matches(segments))
            {
                best = rule;
            }
        }

        return best?.Label;
    }

    private Label? MatchInstallFolder(ScanNode node)
    {
        if (!_installFoldersByName.TryGetValue(node.Name, out var candidates))
        {
            return null;
        }

        var path = node.FullPath;
        foreach (var (folder, label) in candidates)
        {
            if (string.Equals(folder, path, StringComparison.OrdinalIgnoreCase))
            {
                return label;
            }
        }

        return null;
    }

    private Label? MatchContainer(ScanNode node)
    {
        if (node.Parent is null && WinPath.IsDriveRoot(node.Name))
        {
            return DriveLabel;
        }

        return _containerNames.Contains(node.Name) && _containersByPath.TryGetValue(node.FullPath, out var label) ? label : null;
    }

    private Label LabelAppDataFolder(string name)
    {
        if (_appDataLabelsByNormalizedName.TryGetValue(AppNameMatcher.Normalize(name), out var appLabel))
        {
            return appLabel;
        }

        var publisher = AppNameMatcher.NormalizePublisher(name);
        return _publisherFolderLabels.TryGetValue(publisher, out var publisherLabel) ? publisherLabel : UnmatchedAppDataLabel;
    }

    private void AddContainers()
    {
        var appDataRoot = WinPath.GetParent(_folders.RoamingAppData);
        var users = WinPath.GetParent(_folders.UserProfile);

        AddContainer(_folders.ProgramFiles, _programFilesLabel);
        AddContainer(_folders.ProgramFilesX86, _programFilesLabel);
        AddContainer(appDataRoot, _appDataRootLabel);
        AddContainer(_folders.RoamingAppData, _appDataFolderLabel);
        AddContainer(_folders.LocalAppData, _appDataFolderLabel);
        AddContainer(_folders.LocalLowAppData, _appDataFolderLabel);
        AddContainer(_folders.ProgramData, _programDataLabel);
        AddContainer(users, _usersLabel);
        foreach (var folder in new[]
        {
            _folders.UserProfile, _folders.Desktop, _folders.Documents, _folders.Downloads,
            _folders.Pictures, _folders.Music, _folders.Videos,
        })
        {
            AddContainer(folder, _windowsFolderLabel);
        }

        _containers.Add(DriveLabel);

        void AddContainer(string? path, Label label)
        {
            if (string.IsNullOrEmpty(path) || WinPath.IsDriveRoot(path))
            {
                return;
            }

            var folder = path.TrimEnd(WinPath.Separator);
            _containersByPath.TryAdd(folder, label);
            _containerNames.Add(WinPath.GetName(folder));
            _containers.Add(label);
        }
    }

    private void AddMarkedFolders(IReadOnlyList<string> folders)
    {
        foreach (var folder in folders)
        {
            var path = folder.Trim().TrimEnd(WinPath.Separator);
            if (path.Length > 0)
            {
                _markedPaths.Add(path);
                _markedNames.Add(WinPath.GetName(path));
            }
        }

        if (_markedPaths.Count == 0)
        {
            return;
        }

        _insideMarked.Add(MarkedAsYoursLabel);
        foreach (var label in new[] { DriveLabel, _appDataRootLabel, _appDataFolderLabel, _windowsFolderLabel, _usersLabel })
        {
            var kept = label with { };
            _keptInsideMarked[label] = kept;
            _insideMarked.Add(kept);
        }
    }

    private void AddRules(RuleSet rules)
    {
        foreach (var rule in rules.Rules)
        {
            if (ResolvedRule.Create(rule, _folders) is not { } resolved)
            {
                continue; // a token this PC doesn't have (no Program Files (x86) on some PCs)
            }

            var name = resolved.Segments[^1];
            if (name.Contains('*'))
            {
                _rulesWithWildcardName.Add(resolved);
            }
            else
            {
                if (!_rulesByName.TryGetValue(name, out var list))
                {
                    _rulesByName[name] = list = [];
                }

                list.Add(resolved);
            }
        }
    }

    private void AddApps(IReadOnlyList<InstalledApp> apps)
    {
        var tooBroad = new[]
        {
            _folders.SystemDrive, _folders.Windows, _folders.ProgramFiles, _folders.ProgramFilesX86, _folders.ProgramData,
            _folders.UserProfile, _folders.RoamingAppData, _folders.LocalAppData, _folders.LocalLowAppData, _folders.Downloads,
            WinPath.GetParent(_folders.RoamingAppData), WinPath.GetParent(_folders.UserProfile),
        }.Where(f => !string.IsNullOrEmpty(f)).Select(f => f!.TrimEnd(WinPath.Separator)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var holders = new Dictionary<string, List<InstalledApp>>(StringComparer.OrdinalIgnoreCase);

        foreach (var app in apps)
        {
            var shortName = AppNameMatcher.ShortName(app.Name);
            var installLabel = new Label(LabelKind.AppOwned, shortName,
                $"Installed with {shortName}. Removing it can break the app; uninstall {shortName} in Settings > Apps instead.",
                Selectable: true, AppName: app.Name);
            var dataLabel = new Label(LabelKind.AppOwned, shortName,
                $"Settings and data {shortName} keeps here. Removing it may reset or break {shortName}.",
                Selectable: true, AppName: app.Name);

            _appDataLabelsByAppName.TryAdd(app.Name, dataLabel);
            var normalized = AppNameMatcher.Normalize(app.Name);
            if (normalized.Length >= 3)
            {
                _appDataLabelsByNormalizedName.TryAdd(normalized, dataLabel);
            }

            var folder = CleanFolder(app.InstallFolder);
            if (folder is null || WinPath.IsDriveRoot(folder) || tooBroad.Contains(folder) || WinPath.IsSameOrUnder(folder, _folders.Windows))
            {
                continue; // an install folder this broad would claim things the app doesn't own
            }

            var name = WinPath.GetName(folder);
            if (!_installFoldersByName.TryGetValue(name, out var list))
            {
                _installFoldersByName[name] = list = [];
            }

            list.Add((folder, installLabel));

            // Program Files\Google holds Chrome deeper down: remember it so it isn't called "left over".
            foreach (var programFiles in new[] { _folders.ProgramFiles, _folders.ProgramFilesX86 })
            {
                if (!string.IsNullOrEmpty(programFiles) && WinPath.IsSameOrUnder(folder, programFiles)
                    && !string.Equals(folder, programFiles.TrimEnd(WinPath.Separator), StringComparison.OrdinalIgnoreCase))
                {
                    var below = folder[(programFiles.TrimEnd(WinPath.Separator).Length + 1)..];
                    var child = WinPath.Combine(programFiles, below.Split(WinPath.Separator)[0]);
                    if (!string.Equals(child, folder, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!holders.TryGetValue(child, out var held))
                        {
                            holders[child] = held = [];
                        }

                        held.Add(app);
                    }
                }
            }
        }

        foreach (var (child, held) in holders)
        {
            _programFilesFoldersHoldingApps[child] = new Label(LabelKind.InstalledApps, "Installed apps",
                $"Holds installed apps: {string.Join(", ", held.Select(a => AppNameMatcher.ShortName(a.Name)).Distinct())}. "
                    + "Remove them in Settings > Apps.",
                Selectable: true);
        }

        AddPublishers(apps);
    }

    private void AddPublishers(IReadOnlyList<InstalledApp> apps)
    {
        var byPublisher = apps
            .Where(a => !string.IsNullOrWhiteSpace(a.Publisher))
            .GroupBy(a => AppNameMatcher.NormalizePublisher(a.Publisher!))
            .Where(g => g.Key.Length >= 3);

        foreach (var group in byPublisher)
        {
            var publisherApps = group.ToList();
            if (publisherApps.Count == 1)
            {
                // A publisher with one app: its folder is that app's data.
                _publisherFolderLabels[group.Key] = _appDataLabelsByAppName[publisherApps[0].Name];
                continue;
            }

            var shortPublisher = AppNameMatcher.ShortPublisher(publisherApps[0].Publisher!);
            var reason = $"Data {shortPublisher}'s apps keep here. Removing it may reset or break them.";
            var folderLabel = new Label(LabelKind.AppData, "App data", reason, Selectable: true);
            var contentsLabel = new Label(LabelKind.AppData, "App data", reason, Selectable: true);
            _publisherFolderLabels[group.Key] = folderLabel;
            _publisherAppsByLabel[folderLabel] = new PublisherApps(publisherApps, contentsLabel);
        }
    }

    private static string? CleanFolder(string? folder)
    {
        var cleaned = folder?.Trim().Trim('"').Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            return null;
        }

        return WinPath.IsDriveRoot(cleaned) ? cleaned : cleaned.TrimEnd(WinPath.Separator);
    }

    /// <summary>The apps of one publisher, and the label for folders inside its folder that match none of them.</summary>
    private sealed record PublisherApps(IReadOnlyList<InstalledApp> Apps, Label ContentsLabel);

    /// <summary>A rule with its tokens replaced by this PC's folders, split into folder names.</summary>
    private sealed class ResolvedRule
    {
        private ResolvedRule(string[] segments, Label label)
        {
            Segments = segments;
            Label = label;
            // More folder levels first, then more literal characters: "WindowsApps" beats "Windows*".
            Specificity = (segments.Length * 1000) + segments.Sum(s => s.Count(c => c != '*'));
        }

        public string[] Segments { get; }

        public Label Label { get; }

        public int Specificity { get; }

        public static ResolvedRule? Create(PathRule rule, KnownFolders folders)
        {
            var path = rule.Pattern;
            foreach (var (token, value) in TokenValues(folders))
            {
                if (path.Contains(token, StringComparison.Ordinal))
                {
                    if (string.IsNullOrEmpty(value))
                    {
                        return null;
                    }

                    path = path.Replace(token, value.TrimEnd(WinPath.Separator), StringComparison.Ordinal);
                }
            }

            var segments = path.Split(WinPath.Separator, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0)
            {
                return null;
            }

            return new ResolvedRule(segments, new Label(rule.Kind, rule.Chip, rule.Reason, Selectable: rule.Kind != LabelKind.System, Rule: rule));
        }

        public bool Matches(string[] pathSegments)
        {
            if (pathSegments.Length != Segments.Length)
            {
                return false;
            }

            for (var i = 0; i < Segments.Length; i++)
            {
                var pattern = Segments[i];
                var matches = pattern.Contains('*')
                    ? FileSystemName.MatchesSimpleExpression(pattern, pathSegments[i], ignoreCase: true)
                    : string.Equals(pattern, pathSegments[i], StringComparison.OrdinalIgnoreCase);
                if (!matches)
                {
                    return false;
                }
            }

            return true;
        }

        private static IEnumerable<(string Token, string? Value)> TokenValues(KnownFolders folders) =>
        [
            ("{SystemDrive}", folders.SystemDrive),
            ("{Windows}", folders.Windows),
            ("{ProgramFilesX86}", folders.ProgramFilesX86),
            ("{ProgramFiles}", folders.ProgramFiles),
            ("{ProgramData}", folders.ProgramData),
            ("{UserProfile}", folders.UserProfile),
            ("{RoamingAppData}", folders.RoamingAppData),
            ("{LocalAppData}", folders.LocalAppData),
            ("{LocalLowAppData}", folders.LocalLowAppData),
            ("{Downloads}", folders.Downloads),
            ("{AnyDrive}", "*:"),
        ];
    }
}
