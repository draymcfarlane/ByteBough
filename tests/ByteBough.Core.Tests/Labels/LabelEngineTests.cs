using ByteBough.Core.Labels;
using ByteBough.Core.Scanning;
using ByteBough.Core.Tests.Fakes;

namespace ByteBough.Core.Tests.Labels;

public class LabelEngineTests
{
    private static readonly KnownFolders Folders = TestFolders.You;

    private static readonly InstalledApp XyzEditor = new("Xyz Editor 2.3 (64-bit)", "Xyz Corp", @"C:\Program Files\Xyz Editor");
    private static readonly InstalledApp Steam = new("Steam", "Valve Corporation", @"C:\Program Files (x86)\Steam");
    private static readonly InstalledApp BroadApp = new("Broad App", "Broad Inc.", @"C:\");
    private static readonly InstalledApp Chrome = new("Google Chrome", "Google LLC", @"C:\Program Files\Google\Chrome\Application");
    private static readonly InstalledApp GoogleDrive = new("Google Drive", "Google LLC", @"C:\Program Files\Google\Drive File Stream");

    private readonly LabelEngine _engine = new(RuleSet.LoadBuiltIn(), Folders, [XyzEditor, Steam, BroadApp, Chrome, GoogleDrive]);

    [Theory]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Windows\System32\drivers\etc")]
    public void Windows_and_everything_inside_is_System_and_unselectable(string path)
    {
        var label = LabelOf(path);

        Assert.Equal(LabelKind.System, label.Kind);
        Assert.False(label.Selectable);
        Assert.Equal("System", label.Chip);
        Assert.NotEmpty(label.Reason);
    }

    [Fact]
    public void System_rules_ignore_case()
    {
        Assert.Equal(LabelKind.System, LabelOf(@"c:\WINDOWS\system32").Kind);
    }

    [Theory]
    [InlineData(@"C:\pagefile.sys")]
    [InlineData(@"C:\hiberfil.sys")]
    [InlineData(@"C:\swapfile.sys")]
    [InlineData(@"D:\pagefile.sys")]
    public void Pagefile_hiberfil_swapfile_are_System(string path)
    {
        // Hidden only, so it's the rule (not the System attribute) that decides.
        Assert.Equal(LabelKind.System, LabelOf(path, isFile: true, FileAttributes.Hidden).Kind);
    }

    [Theory]
    [InlineData(@"E:\$Recycle.Bin")]
    [InlineData(@"C:\$Recycle.Bin\S-1-5-21-1\$RABC123.txt")]
    [InlineData(@"D:\System Volume Information")]
    public void Recycle_Bin_is_System_on_any_drive(string path)
    {
        Assert.Equal(LabelKind.System, LabelOf(path).Kind);
    }

    [Fact]
    public void System_attribute_file_in_drive_root_is_System()
    {
        var label = LabelOf(@"C:\BOOTNXT", isFile: true, FileAttributes.Hidden | FileAttributes.System);

        Assert.Equal(LabelKind.System, label.Kind);
        Assert.False(label.Selectable);
    }

    [Fact]
    public void System_attribute_folder_in_drive_root_is_System()
    {
        // The "Documents and Settings" junction Windows keeps for old programs.
        var label = LabelOf(@"C:\Documents and Settings", isFile: false,
            FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint);

        Assert.Equal(LabelKind.System, label.Kind);
        Assert.False(label.Selectable);
    }

    [Fact]
    public void desktop_ini_in_Documents_is_Your_files()
    {
        var label = LabelOf(@"C:\Users\you\Documents\desktop.ini", isFile: true, FileAttributes.Hidden | FileAttributes.System);

        Assert.Equal(LabelKind.YourFiles, label.Kind);
    }

    [Theory]
    [InlineData(@"C:\Users\you\AppData\Local\npm-cache")]
    [InlineData(@"C:\Users\you\AppData\Local\npm-cache\_cacache\index-v5")]
    public void Npm_cache_is_Cache_safe(string path)
    {
        var label = LabelOf(path);

        Assert.Equal(LabelKind.Cache, label.Kind);
        Assert.Equal("Cache · safe", label.Chip);
        Assert.True(label.Selectable);
    }

    [Fact]
    public void Temp_is_Temp_safe()
    {
        var label = LabelOf(@"C:\Users\you\AppData\Local\Temp\setup.log", isFile: true);

        Assert.Equal(LabelKind.Temp, label.Kind);
        Assert.Equal("Temp · safe", label.Chip);
        Assert.Equal("Files older than 7 days are safe to remove.", label.Reason);
    }

    [Theory]
    [InlineData(@"C:\Users\you\AppData\Local\Google\Chrome\User Data\Default\Cache\Cache_Data")]
    [InlineData(@"C:\Users\you\AppData\Local\Google\Chrome\User Data\Profile 2\Code Cache")]
    [InlineData(@"C:\Users\you\AppData\Local\Google\Chrome\User Data\Default\GPUCache")]
    [InlineData(@"C:\Users\you\AppData\Local\Microsoft\Edge\User Data\Default\Cache")]
    [InlineData(@"C:\Users\you\AppData\Local\Mozilla\Firefox\Profiles\ab12.default-release\cache2\entries")]
    public void Chrome_cache_in_any_profile_is_Cache(string path)
    {
        Assert.Equal(LabelKind.Cache, LabelOf(path).Kind);
    }

    [Fact]
    public void Steam_shader_cache_inside_Steam_is_Cache_not_AppOwned()
    {
        Assert.Equal(LabelKind.Cache, LabelOf(@"C:\Program Files (x86)\Steam\steamapps\shadercache").Kind);
        Assert.Equal(LabelKind.Cache, LabelOf(@"C:\Program Files (x86)\Steam\steamapps\shadercache\730\x.bin", isFile: true).Kind);
        Assert.Equal("Steam", LabelOf(@"C:\Program Files (x86)\Steam\steamapps\common").Chip);
    }

    [Fact]
    public void Folder_under_install_folder_is_AppOwned_with_app_name()
    {
        var label = LabelOf(@"C:\Program Files\Xyz Editor\plugins");

        Assert.Equal(LabelKind.AppOwned, label.Kind);
        Assert.Equal("Xyz Editor", label.Chip);
        Assert.Equal("Xyz Editor 2.3 (64-bit)", label.AppName);
        Assert.True(label.Selectable);
    }

    [Theory]
    [InlineData(@"C:\Program Files")]
    [InlineData(@"C:\Program Files (x86)")]
    public void Program_Files_is_Installed_apps(string path)
    {
        var label = LabelOf(path);

        Assert.Equal(LabelKind.InstalledApps, label.Kind);
        Assert.Equal("Installed apps", label.Chip);
    }

    [Fact]
    public void Unclaimed_Program_Files_folder_is_App_files()
    {
        var label = LabelOf(@"C:\Program Files\OldTool");

        Assert.Equal(LabelKind.AppOwned, label.Kind);
        Assert.Equal("App files", label.Chip);
        Assert.Contains("left over", label.Reason);
        Assert.Null(label.AppName);
    }

    [Fact]
    public void Program_Files_folder_holding_installed_apps_is_not_called_left_over()
    {
        var label = LabelOf(@"C:\Program Files\Google");

        Assert.Equal(LabelKind.InstalledApps, label.Kind);
        Assert.DoesNotContain("left over", label.Reason);
        Assert.Equal("Google Chrome", LabelOf(@"C:\Program Files\Google\Chrome\Application\chrome.exe", isFile: true).Chip);
    }

    [Fact]
    public void Roaming_XyzEditor_matches_Xyz_Editor()
    {
        var label = LabelOf(@"C:\Users\you\AppData\Roaming\XyzEditor");

        Assert.Equal(LabelKind.AppOwned, label.Kind);
        Assert.Equal("Xyz Editor", label.Chip);
    }

    [Fact]
    public void AppData_folder_named_for_a_publisher_is_matched_one_level_deeper()
    {
        Assert.Equal(LabelKind.AppData, LabelOf(@"C:\Users\you\AppData\Local\Google").Kind);
        Assert.Equal("Google Chrome", LabelOf(@"C:\Users\you\AppData\Local\Google\Chrome\User Data").Chip);
    }

    [Fact]
    public void Unmatched_AppData_folder_is_App_data()
    {
        var label = LabelOf(@"C:\Users\you\AppData\Roaming\Mystery");

        Assert.Equal(LabelKind.AppData, label.Kind);
        Assert.Equal("App data", label.Chip);
        Assert.True(label.Selectable);
    }

    [Theory]
    [InlineData(@"C:\Users\you\AppData")]
    [InlineData(@"C:\Users\you\AppData\Roaming")]
    [InlineData(@"C:\Users\you\AppData\Local")]
    [InlineData(@"C:\Users\you\AppData\LocalLow")]
    [InlineData(@"C:\ProgramData")]
    public void AppData_and_its_folders_are_App_data(string path)
    {
        Assert.Equal("App data", LabelOf(path).Chip);
    }

    [Fact]
    public void Too_broad_install_folder_is_ignored()
    {
        Assert.Equal(LabelKind.Unknown, LabelOf(@"C:\Intel").Kind); // "Broad App" says it lives in C:\
    }

    [Theory]
    [InlineData(@"C:\Users\you\Documents\report.docx", true)]
    [InlineData(@"C:\Users\you\Downloads", false)]
    public void Profile_files_are_Your_files(string path, bool isFile)
    {
        var label = LabelOf(path, isFile);

        Assert.Equal(LabelKind.YourFiles, label.Kind);
        Assert.Equal("Your files", label.Chip);
    }

    [Fact]
    public void Other_drive_files_are_Your_files()
    {
        Assert.Equal(LabelKind.YourFiles, LabelOf(@"E:\Recording\a.mov", isFile: true).Kind);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"E:\")]
    public void Drive_root_is_Drive(string path)
    {
        var label = LabelOf(path);

        Assert.Equal(LabelKind.Drive, label.Kind);
        Assert.Equal("Drive", label.Chip);
    }

    [Fact]
    public void Unrecognized_folder_on_C_outside_profile_is_Unknown()
    {
        Assert.Equal(LabelKind.Unknown, LabelOf(@"C:\Intel\Logs").Kind);
    }

    [Fact]
    public void Most_specific_rule_wins()
    {
        // {ProgramFiles}\Windows* and {ProgramFiles}\WindowsApps both match; the literal name is more specific.
        var windowsApps = RuleSet.LoadBuiltIn().Rules.Single(r => r.Pattern == @"{ProgramFiles}\WindowsApps");

        Assert.Equal(windowsApps.Reason, LabelOf(@"C:\Program Files\WindowsApps").Reason);
    }

    [Theory]
    [InlineData(@"C:\Windows\System32")]
    [InlineData(@"C:\Users\you\AppData\Roaming\XyzEditor")]
    [InlineData(@"C:\Users\you\AppData\Local\Temp\sub")]
    [InlineData(@"C:\Program Files\Xyz Editor\plugins")]
    [InlineData(@"C:\Users\you\Documents")]
    [InlineData(@"C:\Intel")]
    public void Scan_started_inside_a_folder_gets_the_same_label_as_a_whole_drive_scan(string path)
    {
        var root = new ScanNode(path, parent: null, NodeKind.Folder, FileAttributes.Directory, default);

        Assert.Equal(LabelOf(path), _engine.LabelFor(root));
    }

    [Theory]
    [InlineData(@"C:\", LabelKind.Drive, false)]
    [InlineData(@"C:\Windows", LabelKind.System, false)]
    [InlineData(@"C:\Program Files", LabelKind.InstalledApps, true)]
    [InlineData(@"C:\Users\you\AppData", LabelKind.AppData, false)]
    [InlineData(@"C:\Program Files\Xyz Editor", LabelKind.AppOwned, true)]
    [InlineData(@"C:\Users\you\AppData\Local\npm-cache", LabelKind.Cache, true)]
    [InlineData(@"C:\Users\you\AppData\Local\Temp", LabelKind.Temp, true)]
    [InlineData(@"C:\Users\you\Documents", LabelKind.YourFiles, false)]
    [InlineData(@"C:\Users\you\Documents\taxes", LabelKind.YourFiles, true)]
    [InlineData(@"C:\Intel", LabelKind.Unknown, true)]
    public void Only_System_items_and_Windows_own_folders_are_unselectable(string path, LabelKind kind, bool selectable)
    {
        var label = LabelOf(path);

        Assert.Equal(kind, label.Kind);
        Assert.Equal(selectable, label.Selectable);
    }

    [Theory]
    [InlineData(@"C:\Users\you\Downloads")]
    [InlineData(@"C:\Users\you\Desktop")]
    [InlineData(@"C:\Users\you\Documents")]
    [InlineData(@"C:\Users\you\Pictures")]
    [InlineData(@"C:\Users\you\Music")]
    [InlineData(@"C:\Users\you\Videos")]
    public void Known_folders_themselves_cant_be_ticked(string folder)
    {
        var label = LabelOf(folder);
        var inside = LabelOf(folder + @"\holiday.zip", isFile: true);

        Assert.False(label.Selectable);
        Assert.Equal("Windows uses this folder. You can tick what's inside it.", label.Reason);
        Assert.Equal(LabelKind.YourFiles, inside.Kind);
        Assert.True(inside.Selectable);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"D:\")]
    [InlineData(@"C:\Users\you")]
    [InlineData(@"C:\Users\you\AppData")]
    [InlineData(@"C:\Users\you\AppData\Roaming")]
    [InlineData(@"C:\Users\you\AppData\Local")]
    [InlineData(@"C:\Users\you\AppData\LocalLow")]
    public void Drive_root_user_folder_and_AppData_folders_cant_be_ticked(string folder)
    {
        Assert.False(LabelOf(folder).Selectable);
    }

    [Fact]
    public void Things_inside_the_user_folder_and_AppData_can_still_be_ticked()
    {
        Assert.True(LabelOf(@"C:\Users\you\projects").Selectable);
        Assert.True(LabelOf(@"C:\Users\you\AppData\Roaming\XyzEditor").Selectable);
        Assert.True(LabelOf(@"D:\Games").Selectable);
    }

    /// <summary>Labels every folder from the drive root down, parent first, the way the walker does.</summary>
    [Theory]
    [InlineData(@"C:\Users\sam")]
    [InlineData(@"C:\Users\sam\Documents\taxes.pdf")]
    [InlineData(@"C:\Users\sam\AppData\Local\Temp")]          // a Temp rule would otherwise make this safe to clear
    [InlineData(@"C:\Users\sam\AppData\Local\npm-cache")]
    public void Another_accounts_folder_and_everything_in_it_is_another_accounts_files(string path)
    {
        var label = LabelOf(path);

        Assert.Equal(LabelKind.OtherAccount, label.Kind);
        Assert.Equal("Another account's files", label.Chip);
        Assert.Equal("Belongs to another account on this PC, so ByteBough leaves it alone.", label.Reason);
        Assert.False(label.Selectable);
    }

    [Theory]
    [InlineData(@"C:\Users\you")]
    [InlineData(@"C:\Users\YOU\Documents")]
    [InlineData(@"C:\Users\Public")]
    [InlineData(@"C:\Users\Default")]
    [InlineData(@"C:\Users\Default User")]
    [InlineData(@"C:\Users\All Users")]
    [InlineData(@"D:\Users\sam")]          // not the Users folder: just a folder on another drive
    [InlineData(@"C:\Users\sam.txt")]      // a file, not an account
    public void Your_profile_and_Public_are_not_another_account(string path)
    {
        Assert.NotEqual(LabelKind.OtherAccount, LabelOf(path, isFile: path.EndsWith(".txt")).Kind);
    }

    private const string MarkedReason = "You marked this folder as yours.";

    private static LabelEngine MarkedEngine(params string[] mineFolders) =>
        new(RuleSet.LoadBuiltIn(), Folders, [XyzEditor, Steam], mineFolders);

    [Fact]
    public void A_folder_you_marked_is_your_files()
    {
        // The rules call npm's folder a cache; you said it's yours.
        var label = LabelOf(MarkedEngine(@"C:\Users\you\AppData\Local\npm-cache"), @"C:\Users\you\AppData\Local\npm-cache");

        Assert.Equal(LabelKind.YourFiles, label.Kind);
        Assert.Equal("Your files", label.Chip);
        Assert.Equal(MarkedReason, label.Reason);
        Assert.True(label.Selectable);
    }

    [Theory]
    [InlineData(@"C:\Users\you\AppData\Local\npm-cache", @"C:\Users\you\AppData\Local\npm-cache\_cacache\index-v5")]
    [InlineData(@"C:\Users\you\AppData\Local\Google", @"C:\Users\you\AppData\Local\Google\Chrome\User Data\Default\Cache")]
    [InlineData(@"C:\Program Files (x86)\Steam", @"C:\Program Files (x86)\Steam\steamapps\shadercache\730")]
    [InlineData(@"C:\Intel", @"C:\Intel\Logs")]
    public void Everything_inside_a_marked_folder_is_your_files(string marked, string inside)
    {
        var label = LabelOf(MarkedEngine(marked), inside);

        Assert.Equal(LabelKind.YourFiles, label.Kind);
        Assert.Equal(MarkedReason, label.Reason);
        Assert.True(label.Selectable);
    }

    [Theory]
    [InlineData(@"C:\Windows", @"C:\Windows")]
    [InlineData(@"C:\Windows", @"C:\Windows\System32\drivers")]
    [InlineData(@"C:\ProgramData", @"C:\ProgramData\Microsoft\Windows\Start Menu")]
    [InlineData(@"C:\Program Files", @"C:\Program Files\WindowsApps")]
    [InlineData(@"D:\", @"D:\$Recycle.Bin\S-1-5-21-1")]
    public void Marking_does_not_override_System(string marked, string path)
    {
        var label = LabelOf(MarkedEngine(marked), path);

        Assert.Equal(LabelKind.System, label.Kind);
        Assert.False(label.Selectable);
    }

    [Theory]
    [InlineData(@"C:\Users\you")]
    [InlineData(@"C:\Users\you\AppData")]
    [InlineData(@"C:\Users\you\AppData\Local")]
    [InlineData(@"C:\Users\you\Documents")]
    [InlineData(@"C:\Users\you\Downloads")]
    public void Windows_own_folders_inside_a_marked_folder_keep_their_label(string folder)
    {
        var label = LabelOf(MarkedEngine(@"C:\Users\you"), folder);

        Assert.Equal(LabelOf(folder), label);
        Assert.True(label.Protected);
        Assert.False(label.Selectable);
    }

    [Theory]
    [InlineData(@"C:\Users\you\AppData\Local\Temp")]
    [InlineData(@"C:\Users\you\AppData\Roaming\XyzEditor")]
    [InlineData(@"C:\Users\you\Downloads\setup-old")]
    public void What_is_inside_Windows_own_folders_in_a_marked_folder_is_your_files(string path)
    {
        var label = LabelOf(MarkedEngine(@"C:\Users\you"), path);

        Assert.Equal(LabelKind.YourFiles, label.Kind);
        Assert.Equal(MarkedReason, label.Reason);
        Assert.True(label.Selectable);
    }

    [Theory]
    [InlineData(@"c:\users\YOU\appdata\local\NPM-CACHE")]
    [InlineData(@"C:\Users\you\AppData\Local\npm-cache\")]
    [InlineData(@" C:\Users\you\AppData\Local\npm-cache ")]
    public void Marked_folders_match_without_case(string marked)
    {
        var engine = MarkedEngine(marked);

        Assert.Equal(MarkedReason, LabelOf(engine, @"C:\Users\you\AppData\Local\npm-cache").Reason);
        Assert.Equal(MarkedReason, LabelOf(engine, @"C:\Users\you\AppData\Local\npm-cache\_cacache").Reason);
    }

    [Fact]
    public void A_marked_drive_still_cant_be_ticked_as_a_whole()
    {
        var engine = MarkedEngine(@"D:\");

        Assert.Equal(LabelKind.Drive, LabelOf(engine, @"D:\").Kind);
        Assert.False(LabelOf(engine, @"D:\").Selectable);
        Assert.Equal(MarkedReason, LabelOf(engine, @"D:\Games").Reason);
    }

    [Theory]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\")]
    public void Another_accounts_files_stay_theirs_in_a_marked_folder(string marked)
    {
        var engine = MarkedEngine(marked);

        Assert.Equal(LabelKind.OtherAccount, LabelOf(engine, @"C:\Users\sam").Kind);
        Assert.Equal(LabelKind.OtherAccount, LabelOf(engine, @"C:\Users\sam\AppData\Local\Temp").Kind);
        Assert.Equal(MarkedReason, LabelOf(engine, @"C:\Users\Public\Videos").Reason);
    }

    [Fact]
    public void Folders_next_to_a_marked_folder_are_not_marked()
    {
        var engine = MarkedEngine(@"C:\Users\you\AppData\Local\npm");

        Assert.Equal(LabelKind.Cache, LabelOf(engine, @"C:\Users\you\AppData\Local\npm-cache").Kind);
    }

    private Label LabelOf(string path, bool isFile = false, FileAttributes attributes = FileAttributes.None) =>
        LabelOf(_engine, path, isFile, attributes);

    private static Label LabelOf(LabelEngine engine, string path, bool isFile = false, FileAttributes attributes = FileAttributes.None)
    {
        var names = path.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var node = new ScanNode(names[0] + @"\", parent: null, NodeKind.Folder, FileAttributes.Directory, default);
        node.Label = engine.LabelFor(node);

        for (var i = 1; i < names.Length; i++)
        {
            var last = i == names.Length - 1;
            var kind = last && isFile ? NodeKind.File : NodeKind.Folder;
            var nodeAttributes = !last ? FileAttributes.Directory : isFile ? attributes : attributes | FileAttributes.Directory;
            node = new ScanNode(names[i], node, kind, nodeAttributes, default);
            node.Label = engine.LabelFor(node);
        }

        return node.Label;
    }
}
