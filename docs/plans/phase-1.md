# Phase 1 Implementation Plan: Core, standard scan, Home / Scanning / Explorer, Docker tests

> **For agentic workers:** use superpowers:executing-plans to build this plan task by task. Tasks use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Scan a drive or folder without admin, label what's found (System, App-owned, Cache, Your files), and show it on the Home, Scanning and Explorer screens, with Core tests running on Windows and in a Linux Docker container.

**Architecture:** `ByteBough.Core` holds every decision: the scan tree, the parallel folder walker, labels, and the Explorer/Scanning helpers. It is tested anywhere, including Docker. `ByteBough.Windows` is thin: it reads one folder at a time through Win32, plus the registry and drive information. `ByteBough.App` is WinUI 3 with MVVM, and its view models call into Core.

**Tech stack:** .NET 10, WinUI 3 (Windows App SDK 2.7.0, unpackaged, self-contained), CommunityToolkit.Mvvm 8.4.2, Microsoft.Extensions.DependencyInjection, LiveCharts2 2.2.0, xUnit v3 4.0.4, Docker (`mcr.microsoft.com/dotnet/sdk:10.0`).

**Spec:** `docs/design.md` (§4 Architecture, §5.1 Test container, §7 Phase 1) and `docs/designs/png/1-home.png`, `2-scanning.png`, `3-explorer.png`.

---

## Decided: saving scan results (owner's choice)

**The user chooses.** A new **Scan results** section on the Settings page has two controls:
- **Save full results so you can reopen them without scanning again** (on by default, which matches the design's "Open results"). When it's off, only a summary is kept (path, date, size, file count), and older scans show **Scan again**.
- **Save results to:** a folder shown in monospace with a **Change…** button that opens the folder picker. The default is `%LOCALAPPDATA%\ByteBough\scans`. The section also shows how much space saved results use.
- Network folders are refused. A folder that syncs to the cloud (inside OneDrive) is allowed, but with a warning that file names would leave this PC (safety rule 6).
- The recent-scans list (`recent-scans.json`) and `settings.json` always stay in `%LOCALAPPDATA%\ByteBough`. Only the result files go to the chosen folder.
- Full results are kept for the 10 most recent scans. When a scan drops off the list, ByteBough removes **its own** result file. It only ever removes a `.bbscan` file listed in its index that starts with ByteBough's header, never anything else.

## Calls I made (tell me if you disagree)

1. **The scanner engine lives in Core,** so its tests also run in Docker. Windows only supplies "list one folder", using `GetFileInformationByHandleEx`. That call returns sizes on disk and file IDs in large batches.
2. **There's an extra test project, `tests/ByteBough.Windows.Tests`,** for the Windows-only code. It uses temp folders only and doesn't run in Docker. I'll add it to CLAUDE.md's layout.
3. **Size on disk is the allocated size** from the folder listing. A hard-linked file counts once, at the first place it's found.
4. **Whole-drive scans add a "Space ByteBough couldn't read" row:** used space minus what was found, so totals match the drive. It can't be ticked.
5. **Safety wins over the mock:** C:\ and any other folder that contains System items get a disabled checkbox. The Explorer design shows C:\ as tickable.
6. **New "Unknown" label** for things on C: that sit outside your user folder and that no rule recognizes, such as `C:\Intel`. On other drives, anything unrecognized is "Your files".
7. **Label chips use the designs' wording:** Drive · System · Installed apps · App data · *app name* · Cache · safe · Temp · safe · Your files.
8. **The tree's "Share" bar is the share of the parent folder,** which is what the bars in the Explorer design show.
9. **Folders with more than 500 items** show the largest 500 plus one "+ N smaller items" row, so the list stays smooth.
10. **"Biggest so far" skips past folders where one child holds most of the size,** so it lists `Downloads` rather than `Users`. This matches the Scanning design.
11. **The drive bar turns amber at 80% used** or more.
12. **Visible but not working yet:** the Fast scan checkbox and **Clean up…** are disabled. The Explorer search box and **See suggestions** are hidden. The Suggestions and History pages say which phase they arrive in. Settings shows only its **Scan results** section, and the rest arrives in Phase 3.
13. **Dark theme only** until Phase 3, as design §7 says.
14. **Cancel keeps what was found** and opens Explorer with a "Scan cancelled, sizes are incomplete" note.
15. **If LiveCharts2 2.2.0 doesn't work with Windows App SDK 2.7.0, I'll fall back to 1.8.260921001.** If it still fails, I'll stop and bring you options.

## Global constraints

- SDK: `global.json` pins `10.0.100` with `rollForward: latestFeature`. Core is `net10.0`. Windows is `net10.0-windows`. App is `net10.0-windows10.0.19041.0`, x64, `WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`.
- Core: no Windows APIs. Paths are Windows-style strings (`C:\Users\you`) and are compared **case-insensitively on every OS**. Numbers are formatted with `CultureInfo.InvariantCulture`, so tests behave the same in Docker.
- Safety: Phase 1 has **no code that deletes, moves or writes user files.** ByteBough writes and removes only its own files (settings, the recent-scans list and `.bbscan` result files). Real drives are only ever read. Tests use only temp folders and the in-memory fake drive.
- No network calls and no telemetry.
- Wording and layout match `docs/designs/`. Accent color is `#5BD68A`. Native WinUI controls and Mica are used instead of the hand-drawn window chrome.
- Sizes are **size on disk** in binary units (1 GB = 1024³ bytes), like File Explorer.
- Packages are managed centrally in `Directory.Packages.props`. Versions are the ones in "Tech stack" above, plus `Microsoft.NET.Test.Sdk` 18.12.0 and `xunit.runner.visualstudio` 4.0.2.
- Before every commit, `dotnet build` (0 errors) and `dotnet test` must pass. When Core changed, the Docker tests must pass too.

## Review focus

These are inputs the design implies but doesn't spell out. Each one has a test in the task named in brackets.
1. **Junctions, symlinks and hard links.** For example, `AppData\Local\Application Data` points back at its own parent, and WinSxS is full of hard links. The scan must finish and count nothing twice. [Tasks 3, 4]
2. **A folder that contains System items,** such as C:\ itself or `C:\ProgramData`, can't be ticked. Ticking it would include Windows files. [Tasks 3, 9]
3. **Folders you can't read,** such as `System Volume Information` or other users' profiles, are marked "couldn't read" and the scan carries on. [Tasks 3, 4]
4. **OneDrive online-only files** count as 0 on disk and are never downloaded. OneDrive folders are still scanned. [Task 3. The Win32 reader only ever opens folders, never files, so nothing gets downloaded.]
5. **Huge folders (100,000 files) and paths longer than 260 characters.** Long-path support is turned off on this PC. Explorer stays responsive and nothing is skipped. [Tasks 4, 9]

---

### Task 1: App shell and stack check

This task answers "do WinUI 3 + Windows App SDK 2.7 + LiveCharts2 build with plain `dotnet build`?" before anything depends on it.

**Files:**
- Create: `ByteBough.sln`, `global.json`, `Directory.Build.props` (nullable on, implicit usings, warnings as errors), `Directory.Packages.props`
- Create: `src/ByteBough.App/ByteBough.App.csproj`, `app.manifest`, `App.xaml(.cs)`, `MainWindow.xaml(.cs)`, `Styles/Theme.xaml`, `Views/PlaceholderPage.xaml(.cs)`, `Views/ExplorerPage.xaml(.cs)` (temporary sample pie)

**Builds:** a window with a Mica backdrop and a custom title bar showing the sprout glyph and "ByteBough". A left `NavigationView` lists Home, Explorer, Suggestions, History and Settings as text only, with the built-in settings and back buttons off. The theme is forced to dark, and the accent (`SystemAccentColor` and its variants) is overridden to `#5BD68A`. The Explorer page shows a LiveCharts2 donut with the design's sample data. The other pages say "Arrives in Phase 2" or "Arrives in Phase 3".

- [ ] Create the solution and shared build files. Build the App project and confirm `dotnet build` reports 0 errors.
- [ ] Run `dotnet run --project src/ByteBough.App`, take a screenshot, and compare the sidebar and title bar with `3-explorer.png`.
- [ ] **Gate:** if LiveCharts2 fails, retry with Windows App SDK 1.8.260921001. If WinUI can't build without Visual Studio, or the chart still fails, **stop and report options.**
- [ ] Commit: `Add WinUI 3 app shell with navigation, Mica and a sample LiveCharts2 pie`

**How you'll see it:** `dotnet run --project src/ByteBough.App`

### Task 2: Core project, size formatting, Docker test container

**Files:**
- Create: `src/ByteBough.Core/ByteBough.Core.csproj`, `Formatting/ByteSize.cs`, `Formatting/CountFormat.cs`
- Create: `tests/ByteBough.Core.Tests/ByteBough.Core.Tests.csproj`, `Formatting/ByteSizeTests.cs`, `Formatting/CountFormatTests.cs`
- Create: `docker/Dockerfile.tests`, `docker/compose.yaml` (service `tests`), `.dockerignore`

**Produces:** `ByteSize.Format(long bytes) : string`, `CountFormat.Compact(long n) : string`, `CountFormat.Full(long n) : string`

The Dockerfile copies only `global.json`, the `Directory.*.props` files and the two Core `.csproj` files, then restores. It then copies the source and runs `dotnet test` as the entry point. Restore gets its own cached layer, and the Windows-only projects never enter the container.

- [ ] Write the failing tests:
  - `ByteSize.Format`: `0 → "0 B"`, `512 → "512 B"`, `1_536 → "1.5 KB"`, `39_845_888 → "38 MB"`, `6_549_825_126 → "6.1 GB"`, `9_663_676_416 → "9.0 GB"`, `11_489_037_517 → "10.7 GB"`, `76_235_669_504 → "71 GB"`, `442_381_631_488 → "412 GB"`, `1_484_340_697_498 → "1.35 TB"`, `1_099_511_627_775 → "1.00 TB"` (never "1024 GB")
  - `CountFormat`: `Compact(4_120) → "4,120"`, `Compact(38_000) → "38K"`, `Compact(1_200_000) → "1.2M"`, `Full(812_440) → "812,440"`
- [ ] Run `dotnet test` and confirm it FAILS because the types don't exist yet.
- [ ] Implement the formatters:
  - `ByteSize`: binary units. Under 10, show one decimal. From 10 to 99.9, show one decimal and drop a trailing ".0". From 100 up, show whole numbers. TB always gets two decimals. If rounding reaches 1024, move up a unit.
  - `CountFormat.Compact`: under 10,000, show the full number with separators. Up to 999K, show whole thousands ("38K"). From a million up, show one decimal ("1.2M").
- [ ] Run `dotnet test` and confirm it PASSES. Then run `docker compose -f docker/compose.yaml run --rm tests` and confirm the same tests pass on Linux.
- [ ] Commit: `Add Core and test projects with size formatting, and the Docker test container`

### Task 3: Scan tree and parallel folder walker (Core)

**Files:**
- Create in `src/ByteBough.Core/`: `Paths/WinPath.cs`, `Labels/Label.cs`, `Labels/LabelKind.cs`, `Scanning/{ScanNode, DirectoryEntry, DirectoryListing, IDirectoryReader, ILabeler, DirectoryWalker, ScanSession, ScanProgress, ScanRequest, IFileSystemScanner}.cs`
- Create in `tests/ByteBough.Core.Tests/`: `Fakes/FakeDrive.cs` (the fake-drive generator: an in-memory `IDirectoryReader` built with `.File()`, `.Folder()`, `.Junction()`, `.HardLink()`, `.CloudFile()` and `.Denied()`), `Paths/WinPathTests.cs`, `Scanning/DirectoryWalkerTests.cs`

**Produces:**
```csharp
public static class WinPath { string Combine(string folder, string name); bool IsSameOrUnder(string path, string root); string GetName(string path); }
public enum LabelKind { Drive, System, InstalledApps, AppData, AppOwned, Cache, Temp, YourFiles, Unknown }
public sealed record Label(LabelKind Kind, string Chip, string Reason, bool Selectable, string? AppName = null);
public readonly record struct DirectoryEntry(string Name, bool IsFolder, long LogicalSize, long AllocatedSize,
    FileAttributes Attributes, uint ReparseTag, DateTime LastWriteUtc, DateTime LastAccessUtc, ulong FileId);
public sealed record DirectoryListing(IReadOnlyList<DirectoryEntry> Entries, bool CouldNotRead);
public interface IDirectoryReader { DirectoryListing Read(string folderPath); }   // never throws for one folder's problems
public interface ILabeler { Label LabelFor(ScanNode node); }                      // called once per node, parent first
public enum NodeKind { File, Folder, UnreadableSpace }
public sealed class ScanNode {   // sizes and counts are rolled up and read with Interlocked/Volatile
  string Name; ScanNode? Parent; NodeKind Kind; string FullPath { get; } // FullPath is built from Parent, not stored
  long SizeOnDisk; long LogicalSize; long FileCount; long FolderCount; DateTime LastWriteUtc; FileAttributes Attributes;
  bool CouldNotRead; bool ContainsSystem; Label Label;
  IReadOnlyList<ScanNode> Children;  // published in one assignment when the folder has been read
}
public sealed record ScanRequest(string RootPath, long? ExpectedBytes, int MaxParallelism = 8); // ExpectedBytes = drive used space
public sealed class DirectoryWalker(IDirectoryReader reader, ILabeler labeler) { ScanSession Start(ScanRequest request, CancellationToken ct); }
public sealed class ScanSession { ScanNode Root; Task<ScanOutcome> Completion; TimeSpan Elapsed; ScanProgress GetProgress(); }
public readonly record struct ScanProgress(long Files, long Folders, long BytesFound, long LabeledBytes, string CurrentPath, int UnreadableFolders);
public enum ScanOutcome { Completed, Cancelled }
public interface IFileSystemScanner { ScanSession Start(ScanRequest request, ILabeler labeler, CancellationToken ct); }
```

**Walker rules:**
- A folder that is a reparse point is listed but **not entered**, unless its tag is a cloud-files tag (OneDrive), in which case it is entered.
- A file whose non-zero `FileId` was already counted in this scan gets size 0.
- A node labeled System sets `ContainsSystem` on all of its ancestors.
- `LabeledBytes` counts bytes whose label isn't `Unknown`.
- When the scan completes (not cancelled) and `ExpectedBytes > BytesFound`, the walker adds a root child named "Space ByteBough couldn't read". It is a System label that can't be selected.

- [ ] Write the failing tests:
  - `WinPathTests`: `IsSameOrUnder(@"c:\windows\system32", @"C:\Windows")` is true. `IsSameOrUnder(@"C:\WindowsApps", @"C:\Windows")` is false. `IsSameOrUnder(@"C:\Windows", @"C:\Windows\")` is true. `Combine(@"C:\", "Users") == @"C:\Users"`.
  - `Rolls_up_sizes_and_counts_to_every_ancestor`: a 1 MB file in `a\b` and a 2 MB file in `a` give `a.SizeOnDisk == 3 MB`, `root.FileCount == 2` and `root.FolderCount == 2`.
  - `Size_on_disk_is_allocated_size_and_logical_size_is_kept`: logical size 100 and allocated size 4096 give `SizeOnDisk == 4096` and `LogicalSize == 100`.
  - `Online_only_cloud_file_counts_zero_on_disk`: logical size 2 GB with 0 allocated gives `SizeOnDisk == 0`.
  - `Cloud_folder_is_scanned`
  - `Hard_linked_file_is_counted_once`: two entries with the same FileId of 4 MB give `root.SizeOnDisk == 4 MB`.
  - `Junction_loop_is_listed_but_not_followed`: the scan completes, the junction node has no children, and totals aren't doubled.
  - `Unreadable_folder_is_marked_and_scan_continues`: `CouldNotRead` is true, `UnreadableFolders == 1`, siblings are counted, and the outcome is `Completed`.
  - `System_label_marks_ancestors_ContainsSystem`: with a stub labeler that marks `Windows\System32` as System, `C:\` and `Windows` have `ContainsSystem` set, and `Users` doesn't.
  - `Whole_drive_scan_adds_space_it_could_not_read`: with `ExpectedBytes` set to found + 5 GB, the root has an `UnreadableSpace` child of 5 GB that isn't selectable.
  - `Cancel_stops_promptly_and_keeps_partial_tree`: cancelling after 100 folders makes `Completion` return `Cancelled` within 2 s. The root still has children and there's no `UnreadableSpace` row.
  - `Parallel_scan_totals_are_exact`: 2,000 folders × 5 files give `root.SizeOnDisk` equal to the sum. This catches race conditions.
- [ ] Run `dotnet test` and confirm it FAILS.
- [ ] Implement `WinPath`, `ScanNode` and `DirectoryWalker`. Workers take folders from a shared queue, and each folder is read by exactly one worker. A worker builds that folder's child list locally, publishes it once, and adds file sizes to the ancestors with `Interlocked.Add`. Cancellation is checked between folders.
- [ ] Run `dotnet test` and the Docker tests and confirm both PASS.
- [ ] Commit: `Add scan tree model and parallel folder walker with fake-drive tests`

### Task 4: Windows standard scanner

**Files:**
- Create: `src/ByteBough.Windows/ByteBough.Windows.csproj`, `Interop/NativeMethods.cs` (`[LibraryImport]`), `Scanning/Win32DirectoryReader.cs`, `Scanning/StandardScanner.cs`
- Create: `tests/ByteBough.Windows.Tests/ByteBough.Windows.Tests.csproj`, `TempFolder.cs` (creates a fresh folder under `%TEMP%` and deletes it afterwards), `Scanning/Win32DirectoryReaderTests.cs`, `Scanning/StandardScannerTests.cs`

**Produces:** `Win32DirectoryReader : IDirectoryReader` and `StandardScanner : IFileSystemScanner`. `StandardScanner` wraps `DirectoryWalker` and uses `ScanRequest.MaxParallelism` as given. Task 8 sets it to 2 for HDDs.

**Reader:** it opens the **folder** (never the files inside it) with `CreateFileW(FILE_LIST_DIRECTORY, FILE_FLAG_BACKUP_SEMANTICS)` on a `\\?\` path, then reads entries with `GetFileInformationByHandleEx(FileIdBothDirectoryInfo)` into a 64 KB buffer. For reparse points, the reparse tag comes from the `EaSize` field. If a file system doesn't support that call, the reader falls back to `FileFullDirectoryInfo`, which gives no file IDs.

- [ ] Write the failing tests. All of them run inside a `TempFolder`:
  - `Reads_names_sizes_and_folders`: three files (one of 100 KB) and a subfolder. Names, sizes and `IsFolder` match, and `AllocatedSize ≥ 100 KB` for the large file.
  - `Hard_links_share_a_file_id_and_scanner_counts_once`, using `CreateHardLink`
  - `Junction_is_a_reparse_point_and_is_not_followed`, using `mklink /J`, which needs no admin
  - `Path_longer_than_260_characters_is_read`
  - `Odd_names_are_read_exactly`: `"trailing dot."`, `"trailing space "` and `"résumé 📄.txt"`
  - `Folder_with_deny_ACL_is_CouldNotRead`: the test restores the ACL before cleanup.
  - `Missing_folder_is_CouldNotRead_not_an_exception`
- [ ] Run `dotnet test` and confirm it FAILS. Implement the reader and scanner. Run `dotnet test` and confirm it PASSES. The Docker tests are unaffected.
- [ ] Commit: `Add Win32 folder reader and standard scanner with temp-folder tests`

### Task 5: Labeling engine (Core)

**Files:**
- Create in `src/ByteBough.Core/Labels/`: `KnownFolders.cs`, `InstalledApp.cs`, `PathRule.cs`, `RuleSet.cs`, `AppNameMatcher.cs`, `LabelEngine.cs`, `rules.json` (embedded resource)
- Create: `tests/ByteBough.Core.Tests/Labels/{RuleSetTests, AppNameMatcherTests, LabelEngineTests}.cs`

**Produces:**
```csharp
public sealed record KnownFolders(string SystemDrive, string Windows, string ProgramFiles, string ProgramFilesX86, string ProgramData,
    string UserProfile, string RoamingAppData, string LocalAppData, string LocalLowAppData, string Downloads);
public sealed record InstalledApp(string Name, string? Publisher, string? InstallFolder);
public sealed record PathRule(string Id, LabelKind Kind, string Pattern, string Chip, string Reason);
public sealed class RuleSet { int Version; IReadOnlyList<PathRule> Rules; static RuleSet LoadBuiltIn(); static RuleSet Parse(string json); }
public static class AppNameMatcher { string Normalize(string name); InstalledApp? Match(string folderName, IReadOnlyList<InstalledApp> apps); }
public sealed class LabelEngine(RuleSet rules, KnownFolders folders, IReadOnlyList<InstalledApp> apps) : ILabeler;
```

**`rules.json` v1:** each rule is `{ id, kind, pattern, chip, reason }`.
- Patterns use these tokens: `{SystemDrive}`, `{Windows}`, `{ProgramFiles}`, `{ProgramFilesX86}`, `{ProgramData}`, `{UserProfile}`, `{RoamingAppData}`, `{LocalAppData}`, `{LocalLowAppData}`, `{Downloads}` and `{AnyDrive}`. A `*` matches within one folder name.
- **System rules:** `{Windows}`, `pagefile.sys`, `hiberfil.sys`, `swapfile.sys`, `{AnyDrive}System Volume Information`, `{AnyDrive}$Recycle.Bin`, `{ProgramData}\Microsoft\Windows`, `{ProgramFiles}\Windows*` and `{ProgramFiles}\WindowsApps`. Also Windows-owned root folders: `Recovery`, `$WinREAgent`, `$Windows.~BT`, `Windows.old`.
- **Cache rules:** caches for npm, Yarn, pip, NuGet (`v3-cache` and `.nuget\packages`) and pnpm. Browser caches for Chrome and Edge (`User Data\*\Cache`, `Code Cache` and `GPUCache`) and Firefox (`cache2`). The Steam shader cache, the DirectX shader cache and `CrashDumps`.
- **Temp rule:** `{LocalAppData}\Temp`, chip "Temp · safe", with the reason "Files older than 7 days are safe to remove."

**Decision order for each node:**
1. If the parent is System, the node is System.
2. A file with the System attribute **in a drive root** is System. `desktop.ini` elsewhere isn't.
3. If the node's own path matches a rule, the most specific match wins.
4. If the node is under an installed app's folder, it's App-owned with the app's name. The longest matching folder wins, and install folders that are too broad (a drive root, any known folder, or under Windows) are ignored.
5. A direct child of Roaming, Local, LocalLow or ProgramData is matched to an app by name, then by publisher. A publisher match is checked one level deeper for the app. With no match, it gets "App data".
6. Containers: a drive root gets "Drive", Program Files and Program Files (x86) get "Installed apps", and `AppData` and its three subfolders get "App data". A Program Files child that no app claims gets "App files" with a "may be left over" reason.
7. Otherwise, the node inherits its parent's label (containers excepted).
8. Otherwise, anything under the profile or on another drive is "Your files", and the rest is "Unknown".

Only System labels are unselectable.

- [ ] Write the failing tests, using `KnownFolders` for `C:\Users\you`:
  - `RuleSetTests`: the built-in rules parse at version 1, every rule has a reason, and an unknown kind or bad JSON throws an error naming the rule.
  - `AppNameMatcherTests`: `Normalize("Xyz Editor 2.3 (64-bit)") == "xyzeditor"`, and `Match("XyzEditor")` finds "Xyz Editor".
  - `LabelEngineTests`:
    - `Windows_and_everything_inside_is_System_and_unselectable`
    - `System_rules_ignore_case` (`c:\WINDOWS`)
    - `Pagefile_hiberfil_swapfile_are_System`
    - `Recycle_Bin_is_System_on_any_drive` (`E:\$Recycle.Bin`)
    - `System_attribute_file_in_drive_root_is_System`
    - `desktop_ini_in_Documents_is_Your_files`
    - `Npm_cache_is_Cache_safe` (chip `"Cache · safe"`)
    - `Temp_is_Temp_safe`
    - `Chrome_cache_in_any_profile_is_Cache`
    - `Steam_shader_cache_inside_Steam_is_Cache_not_AppOwned`
    - `Folder_under_install_folder_is_AppOwned_with_app_name` (`C:\Program Files\Xyz Editor\plugins` → chip "Xyz Editor")
    - `Program_Files_is_Installed_apps`
    - `Unclaimed_Program_Files_folder_is_App_files`
    - `Roaming_XyzEditor_matches_Xyz_Editor` (the design's example)
    - `Unmatched_AppData_folder_is_App_data`
    - `Too_broad_install_folder_is_ignored` (an app with `C:\` claims nothing)
    - `Profile_files_are_Your_files`
    - `Other_drive_files_are_Your_files` (`E:\Recording\a.mov`)
    - `Unrecognized_folder_on_C_outside_profile_is_Unknown` (`C:\Intel`)
    - `Only_System_is_unselectable` (a theory test over every kind)
- [ ] Run `dotnet test` and confirm it FAILS. Implement, resolving patterns to absolute paths once in the constructor. Run `dotnet test` and the Docker tests and confirm both PASS.
- [ ] Commit: `Add labeling engine with built-in rules.json`

### Task 6: Installed apps, known folders and drives (Windows)

**Files:**
- Create in Core: `Apps/IInstalledAppsProvider.cs`, `Apps/InstallFolderResolver.cs`, `Drives/DriveSummary.cs`, `Drives/IDriveProvider.cs`, `Drives/DriveUsage.cs`, plus tests `Apps/InstallFolderResolverTests.cs` and `Drives/DriveUsageTests.cs`
- Create in Windows: `Apps/RegistryInstalledAppsProvider.cs`, `Folders/KnownFoldersProvider.cs`, `Drives/DriveProvider.cs`, plus read-only tests in `ByteBough.Windows.Tests`

**Produces:**
```csharp
public interface IInstalledAppsProvider { IReadOnlyList<InstalledApp> GetInstalledApps(); }  // HKLM, HKLM\WOW6432Node, HKCU Uninstall keys
public static class InstallFolderResolver { string? Resolve(string? installLocation, string? displayIcon, string? uninstallString); }
public sealed record DriveSummary(string Root, string Name, string Description, bool IsSystemDrive, long TotalBytes, long FreeBytes) { long UsedBytes; }
public interface IDriveProvider { IReadOnlyList<DriveSummary> GetDrives(); }   // ready fixed and removable drives
public static class DriveUsage { bool IsNearlyFull(long usedBytes, long totalBytes); }   // 80% or more
public sealed class KnownFoldersProvider { KnownFolders Get(); }               // SHGetKnownFolderPath, so a moved Downloads folder is found
```
- The drive `Description` reads like "NVMe SSD · system drive", "SSD" or "HDD". It comes from `DeviceIoControl(IOCTL_STORAGE_QUERY_PROPERTY)`, which reports the seek penalty and bus type, opened with zero access so no admin is needed. If that call fails, the media part is left out.

- [ ] Write the failing tests:
  - `InstallFolderResolver`:
    - `InstallLocation "C:\Program Files\Xyz\"` gives `"C:\Program Files\Xyz"`.
    - An empty location with `DisplayIcon "\"C:\Program Files\Xyz\xyz.exe\",0"` gives `"C:\Program Files\Xyz"`.
    - An icon under `C:\Windows\Installer\` gives `null`.
    - `"MsiExec.exe /X{…}"` gives `null`.
  - `DriveUsage`: 412 of 476 GB is true, 1.35 of 1.82 TB is false, and a total of 0 is false.
  - Windows tests (read-only):
    - `Installed_apps_are_read` (at least 1 app, no exceptions)
    - `Known_folders_exist`
    - `System_drive_is_listed_and_marked`
- [ ] Run `dotnet test` and confirm it FAILS, implement, then confirm it PASSES.
- [ ] Commit: `Add installed-app lookup, known folders and drive info`

### Task 7: App wiring and the Home screen

**Files:**
- Create in Core: `Scans/RecentScan.cs`, `Scans/RecentScansList.cs`, `Formatting/RelativeDate.cs`, plus tests `Scans/RecentScansListTests.cs` and `Formatting/RelativeDateTests.cs`
- Create in App: `Services/AppState.cs` (the current scan session and this session's results), `Services/NavigationService.cs`, `Services/RecentScansStore.cs`, `ViewModels/HomeViewModel.cs`, `ViewModels/DriveCardViewModel.cs`, `Views/HomePage.xaml(.cs)`
- Modify: `App.xaml.cs` to register services and view models with dependency injection

**Produces:**
```csharp
public sealed record RecentScan(string Path, DateTime ScannedUtc, long SizeOnDisk, long Files, string? ResultFile = null); // ResultFile set in Task 11
public sealed class RecentScansList { static RecentScansList Load(string json); string ToJson(); IReadOnlyList<RecentScan> Add(RecentScan scan); IReadOnlyList<RecentScan> Items; }
public static class RelativeDate { string Describe(DateTime whenLocal, DateTime nowLocal); }
```
- `RecentScansList` keeps the newest first, holds at most 10, and a new scan of the same path replaces the old one. `Add` returns the entries that were dropped, so Task 11 can remove their result files.

**UI:**
- The heading and subtitle are "What do you want to scan?".
- Each drive card shows the name, drive letter, description, a usage bar that turns amber when nearly full, "412 GB used of 476 GB", "64 GB free" and **Scan C:**.
- **Scan a folder…** uses the Windows App SDK `FolderPicker`.
- The Fast scan checkbox is shown disabled.
- Recent scans show the path, a relative date, size and file count. **Open results** appears for scans held in memory this session. Every other entry shows **Scan again** until Task 11 adds saved results.

- [ ] Write the failing tests:
  - `RecentScansList`:
    - The same path twice keeps one, newer, entry, and `Add` returns the replaced entry.
    - 11 adds keep 10, and the 11th `Add` returns the oldest entry.
    - JSON round-trips.
    - Corrupt JSON gives an empty list and doesn't crash.
  - `RelativeDate`: the same day is `"Today"`, 1 day is `"Yesterday"`, 2 days is `"2 days ago"`, 7–13 days is `"Last week"`, earlier this year is `"Nov 8"`, and last year is `"Nov 8, 2025"`.
- [ ] Run `dotnet test` and confirm it FAILS, implement, then confirm it PASSES.
- [ ] Run the app and compare a screenshot with `1-home.png`.
- [ ] Commit: `Add Home screen with drive cards, folder picker and recent scans`

### Task 8: Scanning screen

**Files:**
- Create in Core: `Scanning/BiggestItems.cs`, `Scanning/ScanEta.cs`, plus tests `Scanning/BiggestItemsTests.cs` and `Scanning/ScanEtaTests.cs`
- Create in App: `Services/ScanService.cs` (builds a `LabelEngine` from known folders, installed apps and the rules, then starts `StandardScanner` with `ExpectedBytes` set to the drive's used space and `MaxParallelism` set to 2 for HDDs and 8 otherwise), `ViewModels/ScanningViewModel.cs`, `Views/ScanningPage.xaml(.cs)`

**Produces:**
```csharp
public static class BiggestItems { IReadOnlyList<ScanNode> Find(ScanNode root, int count = 5); }
public static class ScanEta { TimeSpan? Estimate(long bytesFound, long bytesExpected, TimeSpan elapsed); string Describe(TimeSpan remaining); }
```
- **`BiggestItems`:** start from the root's children. While a folder in the current top `count` has one child holding more than half of its size, replace that folder with its children. Return the top `count`. The unreadable-space row is never included.
- **UI:**
  - The screen shows "Standard scan · C: Windows" above the heading "Scanning C:\".
  - Whole-drive scans show a progress bar with "64% · about 4 seconds left", capped at 99% until the scan is done. Folder scans show a moving bar without a percentage.
  - There are four tiles, a current-path line, and a "Biggest so far" list with bars.
  - A `DispatcherQueueTimer` polls `GetProgress()` every 150 ms.
  - When the scan finishes, the app moves to Explorer. **Explore results so far** opens Explorer while the scan is still running. **Cancel** follows call 14.

- [ ] Write the failing tests:
  - `BiggestItems`: with `C:\{Users\you{Downloads 71, AppData 22, Documents 14}, Windows 38}` and count 3, the result is `[Downloads, Windows, AppData]`.
  - `BiggestItems`: `Never_lists_a_folder_with_its_own_child`, `Fewer_items_than_count_returns_all`, and `Excludes_space_it_could_not_read`.
  - `ScanEta`:
    - `Estimate(64, 100, 7s)` is about 3.94 s, and `Describe` gives `"about 4 seconds left"`.
    - Under 3 s elapsed gives `null`.
    - Found ≥ expected gives `null`.
    - `Describe(90s)` gives `"about 2 minutes left"`.
- [ ] Run `dotnet test` and confirm it FAILS, implement, then confirm it PASSES.
- [ ] Scan a real folder and then a drive. Scanning is read-only. Try **Cancel** mid-scan. Compare a screenshot with `2-scanning.png`.
- [ ] Commit: `Add Scanning screen with live progress and biggest-so-far`

### Task 9: Explorer tree and selection

**Files:**
- Create in Core: `Explorer/TreeRow.cs`, `Explorer/TreeRows.cs`, `Explorer/Selection.cs`, plus tests `Explorer/TreeRowsTests.cs` and `Explorer/SelectionTests.cs`
- Create in App: `ViewModels/ExplorerViewModel.cs`, `ViewModels/TreeRowViewModel.cs`, `Controls/LabelChip.xaml(.cs)`
- Modify: `Views/ExplorerPage.xaml(.cs)` to replace the Task 1 sample

**Produces:**
```csharp
public sealed record TreeRow(ScanNode? Node, int Depth, bool IsExpanded, int HiddenCount = 0, long HiddenSize = 0); // Node null = "+ N smaller items"
public readonly record struct RowChange(int Index, int Removed, int Inserted);
public sealed class TreeRows {
  TreeRows(ScanNode root, int maxChildRows = 500);   // the root starts expanded; children are sorted by size, largest first
  IReadOnlyList<TreeRow> Rows; RowChange Toggle(int index); RowChange Reveal(ScanNode node); int IndexOf(ScanNode node);
}
public sealed class Selection {
  static bool CanSelect(ScanNode node);   // false for System, ContainsSystem, CouldNotRead and UnreadableSpace
  bool TryAdd(ScanNode node); void Remove(ScanNode node); void Clear();
  bool IsSelected(ScanNode node);         // true if the node or an ancestor is selected
  int Count; long TotalSize;              // a selected folder covers its children; nothing is counted twice
}
```
- **UI:**
  - A `ListView` (virtualized) of rows indented by depth, with an expander, checkbox, name, label chip, size, and a share bar showing the share of the parent folder.
  - System rows are dimmed. A disabled checkbox shows a tooltip explaining why.
  - The selection bar reads "3 items selected · 9.3 GB · System items can't be selected", with **Clear selection** and a disabled **Clean up…**.
  - While a scan is running, sizes refresh every second, and the rows are rebuilt when the scan ends.

- [ ] Write the failing tests:
  - `TreeRows`:
    - `Starts_with_root_expanded_and_children_largest_first`
    - `Expand_inserts_children_after_the_row_one_level_deeper`
    - `Collapse_removes_all_descendant_rows`
    - `Toggling_a_file_does_nothing`
    - `Folder_with_1000_children_shows_500_plus_summary_row` (HiddenCount 500, HiddenSize equals the sum of the smallest 500)
  - `Selection`:
    - `System_item_cannot_be_selected`
    - `Folder_containing_System_cannot_be_selected` (C:\)
    - `CouldNotRead_folder_cannot_be_selected`
    - `Selected_folder_covers_children`
    - `Child_of_selected_folder_is_not_counted_twice`
    - `Selecting_parent_absorbs_selected_children` (Count 1)
    - `Design_example_totals`: npm-cache 6.1 GB + Temp 3.2 GB + 38 MB gives Count 3, and `ByteSize.Format(TotalSize) == "9.3 GB"`.
- [ ] Run `dotnet test` and confirm it FAILS, implement, then confirm it PASSES.
- [ ] Run the app. Expand and collapse rows, tick items, and confirm the checkboxes for System items and for C:\ are disabled. Compare with `3-explorer.png`.
- [ ] Commit: `Add Explorer tree with virtualized rows and safe selection`

### Task 10: Explorer pie, details and breadcrumb

**Files:**
- Create in Core: `Explorer/PieSlice.cs`, `Explorer/PieSlices.cs`, plus tests `Explorer/PieSlicesTests.cs`
- Create in App: `ViewModels/PieViewModel.cs`, `ViewModels/DetailsViewModel.cs`
- Modify: `Views/ExplorerPage.xaml(.cs)`

**Produces:** `public sealed record PieSlice(string Name, long Size, ScanNode? Node);` and `PieSlices.For(ScanNode folder, int maxSlices = 5) : IReadOnlyList<PieSlice>`. The result is the largest `maxSlices − 1` children plus "Other" (with `Node` null) when there are more than `maxSlices` children. Zero-size children are left out.

**UI:**
- A LiveCharts2 donut shows the size and relative path in its center ("126 GB" / "Users\you"), with a legend beside it. The slice colors follow the design: amber, teal, blue, purple, then grey for Other.
- Clicking a slice drills into that folder: the breadcrumb updates and the tree reveals the folder.
- The details card shows the name, size on disk (and the actual size when it differs, as design §4 asks), chip, Files, Folders, Last changed, Path and **Why this label**, plus **Open in File Explorer** (`explorer.exe /select,"path"`). Folders that couldn't be read say so.
- A `BreadcrumbBar` reads "C:\ › Users › you".
- **Rescan** reruns the same root.

- [ ] Write the failing tests:
  - `Six_children_give_four_largest_plus_Other`: with Downloads 71, AppData 22, Documents 14, Videos 11, Desktop 5 and Music 3, the result is those four plus `Other 8`.
  - `Five_or_fewer_children_have_no_Other`, `Empty_folder_has_no_slices`, `Zero_size_children_are_left_out` and `File_has_no_slices`.
- [ ] Run `dotnet test` and confirm it FAILS, implement, then confirm it PASSES.
- [ ] Run the app. Click slices and breadcrumbs, and use Open in File Explorer. Compare with `3-explorer.png`.
- [ ] Commit: `Add Explorer donut chart, details panel and breadcrumb`

### Task 11: Saved scan results and the Scan results setting

**Files:**
- Create in Core: `Scans/ScanResultFile.cs`, `Scans/ScanResultsStore.cs`, `Scans/TreeLabeler.cs`, `Settings/AppSettings.cs`, `Settings/SettingsFile.cs`, `Settings/SaveFolderCheck.cs`, plus tests `Scans/ScanResultFileTests.cs`, `Scans/ScanResultsStoreTests.cs`, `Scans/TreeLabelerTests.cs`, `Settings/SettingsFileTests.cs` and `Settings/SaveFolderCheckTests.cs`
- Create in Windows: `Folders/FolderLocationInfo.cs`, which finds the OneDrive folders (from the `OneDrive`, `OneDriveConsumer` and `OneDriveCommercial` environment variables) and checks whether a drive is a network drive
- Create in App: `Services/SettingsService.cs`, `ViewModels/SettingsViewModel.cs`, `Views/SettingsPage.xaml(.cs)` (replacing the placeholder)
- Modify: `ScanService` (record each finished or cancelled scan) and `HomeViewModel` (**Open results** loads a saved file). Remove the App's `Services/RecentScansStore.cs` from Task 7, because Core's `ScanResultsStore` takes over `recent-scans.json`.

**Produces:**
```csharp
public sealed record ScanResultHeader(int FormatVersion, string RootPath, DateTime ScannedUtc, long? ExpectedBytes, ScanOutcome Outcome);
public static class ScanResultFile {
  void Write(Stream stream, ScanResultHeader header, ScanNode root);  // "BBSCAN" header, then Brotli-compressed nodes, depth-first, no recursion
  (ScanResultHeader Header, ScanNode Root) Read(Stream stream);       // InvalidDataException for a wrong header, newer version or truncated file
  bool HasOurHeader(Stream stream);
}
public static class TreeLabeler { void Apply(ScanNode root, ILabeler labeler); }  // labels parent-first and recomputes ContainsSystem
public sealed record AppSettings(bool SaveFullResults = true, string? ResultsFolder = null);  // null = %LOCALAPPDATA%\ByteBough\scans
public static class SettingsFile { AppSettings Load(string json); string ToJson(AppSettings settings); }  // bad or empty JSON gives defaults
public enum SaveFolderProblem { None, NetworkFolder, CloudSynced }
public static class SaveFolderCheck { SaveFolderProblem Check(string folder, IReadOnlyList<string> cloudRoots, bool isNetworkDrive); }
public sealed class ScanResultsStore(string appDataFolder) {   // owns recent-scans.json; result files go to the folder in settings
  IReadOnlyList<RecentScan> Recent { get; }
  RecentScan Record(ScanResultHeader header, ScanNode root, AppSettings settings);  // writes a .bbscan if SaveFullResults, then removes files of dropped scans
  (ScanResultHeader Header, ScanNode Root)? Open(RecentScan scan);                // null if there's no file or it can't be read
  long SavedBytes();
}
```
- **Labels aren't saved.** A reopened scan is labeled again with today's rules and installed apps, so labels never go stale.
- **Files are written safely:** to `name.tmp`, then renamed. They are named `yyyyMMdd-HHmmss-<drive or folder>.bbscan`.
- **Removing a file:** `ScanResultsStore` removes a result file only if it is listed in its index, ends in `.bbscan`, and passes `HasOurHeader`.

**UI (Settings page, Scan results section, styled like `8-settings.png`):**
- A checkbox labeled "Save full results so you can reopen them without scanning again".
- "Save results to:" shows the folder, with a **Change…** button.
- Below that, a line reads "Saved results use 140 MB".
- Picking a network folder shows an error and keeps the old folder. Picking a OneDrive folder shows a warning: "This folder syncs to the cloud, so your file and folder names would leave this PC."
- On Home, **Open results** now works for any recent scan with a saved file. Cancelled scans reopen with the "incomplete" note.

- [ ] Write the failing tests:
  - `ScanResultFile`:
    - `Round_trip_keeps_shape_names_sizes_counts_dates_and_flags`, run on a fake-drive tree that includes `CouldNotRead` and `UnreadableSpace`
    - `Odd_names_survive` (unicode, trailing dot)
    - `Tree_10000_levels_deep_doesnt_overflow`
    - `Wrong_header_throws`, `Newer_version_throws` and `Truncated_file_throws`
  - `ScanResultsStore`, in a temp folder:
    - `Full_results_write_a_bbscan_in_the_chosen_folder`
    - `Summary_only_writes_no_result_file`
    - `Eleventh_scan_removes_the_oldest_result_file`
    - `Never_removes_a_file_without_our_header`
    - `Open_returns_null_when_the_file_is_gone`
    - `No_tmp_file_is_left_after_saving`
  - `TreeLabeler`: `Relabels_a_loaded_tree_and_sets_ContainsSystem`
  - `SettingsFile`: empty or corrupt JSON gives defaults (full results on, default folder), and settings round-trip.
  - `SaveFolderCheck`: `\\server\share` gives `NetworkFolder`, a mapped network drive gives `NetworkFolder`, `C:\Users\you\OneDrive\Scans` gives `CloudSynced` (case-insensitive), and `D:\Scans` gives `None`.
- [ ] Run `dotnet test` and confirm it FAILS, implement, then confirm it PASSES. Run the Docker tests and confirm they PASS. The store tests use temp folders, so they run on Linux too.
- [ ] Scan a folder, close and reopen the app, and use **Open results**. Change the folder in Settings, run another scan, and confirm the new `.bbscan` lands there. Turn full results off and confirm new scans show **Scan again**.
- [ ] Commit: `Add saved scan results with a choice of what to save and where`

### Task 12: Phase 1 check-up

**Files:**
- Modify: `README.md` (how to run the app and the tests), `CLAUDE.md` (add `tests/ByteBough.Windows.Tests` to the layout)

- [ ] Run `dotnet build` and expect 0 warnings. Run `dotnet test` (both test projects) and `docker compose -f docker/compose.yaml run --rm tests`, and expect all to pass.
- [ ] Walk through the whole app: Home, scan a folder, scan C:, Explorer, cancel a scan, restart the app and reopen a saved scan, then change where results are saved. Take screenshots and fix any wording or layout that doesn't match the designs.
- [ ] Commit: `Phase 1 wrap-up: run instructions and layout docs`
- [ ] Show you how to run the app and the Docker tests yourself.
