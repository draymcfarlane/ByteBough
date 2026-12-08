# Phase 2 Implementation Plan: installer and releases, Suggestions, safe clean-up

> **For agentic workers:** use superpowers:executing-plans to build this plan task by task. Tasks use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship ByteBough as `ByteBough-Setup.exe` on GitHub Releases. Add a Suggestions page that finds safe caches, duplicates, likely versions, old downloads and the largest files. Let the user clean up ticked items safely: a review dialog, a second confirmation, the Recycle Bin or a folder they pick, a Result screen and a local log.

**Architecture:**
- **Core** makes every decision: duplicates, versions, old downloads, the suggestion groups, the clean-up plan and its wording, the log, and updating the tree afterwards.
- **Windows** does the work: the Recycle Bin through the Windows shell (`IFileOperation`), moves, Recycle Bin pre-checks, and reading files without downloading OneDrive online-only files.
- **App** adds the Suggestions page, the two-step review dialog, a progress view and the Result page.
- **GitHub Actions** runs the Linux Docker tests and builds the installer on Windows. Pushing a version tag creates a draft Release.

**Tech stack:** Phase 1's stack, plus:
- `System.IO.Hashing` (xxHash128, Microsoft's package)
- Inno Setup 6
- GitHub Actions runners `ubuntu-latest` and `windows-latest`

**Spec:**
- `docs/design.md`: §4 Labeling engine and Clean-up, §5.2 GitHub Actions, §6 Installer, §7 Phase 2
- Designs: `docs/designs/png/4-suggestions.png`, `5-cleanup-review.png`, `5b-cleanup-confirm.png`, `6-cleanup-result.png`
- The safety rules in `CLAUDE.md`

---

## When you get the .exe

**Task 1 builds the installer and the release pipeline first, before any clean-up code exists.** Once Task 1 is done, I'll ask you whether to merge it into `main` and push the tag `v0.1.0`. GitHub then builds `ByteBough-Setup.exe` and attaches it to a **draft** release of Phase 1: scan and explore, which only reads files. You press **Publish** on GitHub when you're happy with it.

**The update checker (Task 13) is built next, right after Task 2, and released as `v0.1.1`.** Every later version then arrives through the app itself. A copy of v0.1.0 has no update checker, so it has to be updated to v0.1.1 by hand once. If v0.1.0 isn't published yet, you can skip it and publish v0.1.1 as the first release.

The end of Phase 2 gets `v0.2.0` the same way, with clean-up included. Any later release is the same two steps:
- Run `git tag v0.2.1` and `git push origin v0.2.1`.
- Press Publish on the draft.

## Calls I made (tell me if you disagree)

**Releases and installer**
1. **Releases start as drafts.** A tag like `v0.2.0` builds the installer and creates a draft release with it attached. Nothing is public until you press Publish.
2. **The installer isn't code-signed.** Windows SmartScreen will warn "Windows protected your PC" until you click **More info → Run anyway**. Signing certificates cost money; we can add one later.
3. **It installs for the current user by default** (no admin), with an option to install for everyone. It adds a Start-menu entry and an uninstaller. Uninstalling **keeps** your settings, saved scans and clean-up log in `%LOCALAPPDATA%\ByteBough`.
4. **Workflows never commit or push to the repo,** so `github-actions[bot]` never appears in Contributors. Only the release job may write, and only to create the release.
5. **I'll push the `phase-2` branch to GitHub so Actions can run on it.** `main` changes only when you OK a merge, and tags only when you say.

**Suggestions**
6. **Nothing is pre-ticked.** That matches the page's own words: "Nothing is selected until you tick it". The newest version in a group is never part of what gets removed at all.
7. **Duplicates are only looked for among "Your files" of 1 MB or more.** Which copy is kept, in order of preference:
   - a copy outside Downloads and Desktop
   - a name without a copy marker such as "(1)" or "- Copy"
   - the oldest copy
   - the shortest path
8. **Duplicates are found when you open Suggestions.** Hashing reads the files, so it shows progress and you can cancel it. The answer is kept for that scan.
9. **Installers for apps you already have count as old downloads at any age.** Other files must be untouched for over 12 months.
10. **"Not opened" needs Windows to track when a file was last opened.** Windows often has that switched off. In that case ByteBough uses the last-changed date and says so: "Last changed before Dec 2025".
11. **"Largest files" lists up to 20 of your files of 100 MB or more** that aren't already in another group. It isn't counted in "You could free up to", because only you know if you still need them.
12. **The Explorer and Suggestions pages keep separate ticks.** Clean up… on either page cleans what's ticked on that page.
13. **Explorer shows the new labels too,** as the design's label list asks: "Duplicate", "Likely version" and "Old download", each with a one-line reason. Versions and old downloads are labeled right after a scan. Duplicates are labeled once the search on Suggestions finishes.

**Clean-up**
14. **Windows' own folders can't be ticked:** a drive root, your user folder, Desktop, Documents, Downloads, Pictures, Music, Videos and the AppData folders. You can still tick what's inside them.
15. **Moves across drives:** everything is copied and checked first. Originals are removed only after every copy succeeded. If any copy fails, **every original stays**. The copies that worked are listed as "Copied, original kept".
16. **Removing originals after a verified copy is a normal delete,** not the Recycle Bin. That's what Windows itself does for a move, and the data is safe in the new folder.
17. **A name clash in the destination gets a number** ("report (2).docx"). Nothing is ever overwritten.
18. **No admin rights in Phase 2.** Items Windows won't let us remove without admin are skipped as "Skipped: needs admin".
19. **After clean-up, Explorer and the saved results update right away,** without a new scan.
20. **"View in History" is hidden until Phase 3.** "Open Recycle Bin" opens the Recycle Bin in File Explorer.
21. **Saved results move to format version 2,** which adds last-opened dates. Version 1 files still open; their last-opened date falls back to the last-changed date.

**Safety while building (rule 7)**
22. **A development lock:** a Debug build (`dotnet run`) refuses to clean anything outside `%USERPROFILE%\ByteBough-Playground` (the playground tool's folder) and the tests' own temp folders. Only the Release build, the one the installer ships, can clean real files.
23. **A small tool, `tools/make-playground.cs`, fills the playground with messy test files.** The real-app walkthrough cleans only those. Safe caches and Old downloads depend on your real AppData and Downloads folders, so they're covered by tests and only *looked at* in the app.
24. **The Recycle Bin tests use real Windows calls.** They leave a few small `bytebough-test-…` files in your Recycle Bin; you can empty them whenever you like.

**Updates (Task 13, the same way Drayspo Studio does it)**
25. **ByteBough asks GitHub for the newest release** when it starts (after 5 seconds) and every 6 hours while it's open. A **Check for updates** button in Settings checks right away. The request carries only the app's version in its User-Agent. Your files, names and paths are never sent.
26. **Automatic checks are on by default,** with a Settings checkbox to turn them off. The design said the only network call is the optional rules download, so `docs/design.md` gets updated to say this too.
27. **It always asks before installing:** "A new version is ready", with the notes for every version you're missing, then **Later** or **Update now**. **Later** keeps it quiet until ByteBough restarts or an even newer version comes out. A sidebar card ("Update available") stays until you update.
28. **Only full releases are offered.** Drafts and pre-releases are ignored. A development build (`dotnet run`) never updates itself.
29. **The download is checked before it runs.** Each release gets a `ByteBough-Setup.exe.sha256` file, made by the release job. The installer must come from this repo's GitHub Releases and its SHA-256 must match, or it's deleted and nothing is installed.
30. **Installing runs the normal installer silently** for the same scope you installed (just you, or everyone, which shows the Windows admin prompt). ByteBough closes, Setup shows its small progress window, then opens ByteBough again. A copy that wasn't installed by the installer gets **Open release page** instead of **Update now**.
31. **Update now is disabled while a scan or a clean-up is running.**

## Global constraints

- Everything in Phase 1's global constraints still applies:
  - the SDK pin
  - Core has no Windows APIs
  - paths are compared case-insensitively
  - numbers use the invariant culture
  - binary units
  - package versions are central
  - wording and layout match the designs, with accent `#5BD68A`
- **The safety rules in CLAUDE.md, made concrete:**
  - Only two classes ever touch user files: `RecycleBinExecutor` and `MoveExecutor`, both in ByteBough.Windows.
  - Both act only on a `CleanupPlan` created after the second confirmation.
  - Both re-check every item just before acting on it: it can still be ticked, it still exists, and the development lock allows it.
- **No permanent deletes of user items.** The only `File.Delete` or `Directory.Delete` on a user path is `MoveExecutor` removing originals after every copy was verified. ByteBough's own files (results, temp files, the log) are the only other deletes. The Task 12 check-up searches the code for this.
- Every clean-up outcome, including skips and failures, is appended to `%LOCALAPPDATA%\ByteBough\cleanup-log.jsonl` as it happens, one line per item.
- **Tests that clean or move work only inside temp folders they create,** under `%TEMP%\ByteBough.Tests`.
- No telemetry. The app's only network use is the update check (one request to GitHub's Releases API) and, after you click **Update now**, the installer download. GitHub Actions only builds; it never sees your files.
- Commits are authored by you, with no `Co-Authored-By` lines, so the owner stays the sole contributor.
- Before every commit:
  - `dotnet build` with 0 warnings
  - `dotnet test` passes
  - when Core changed, the Docker tests pass too
- Once the CI workflow exists, the `phase-2` branch must be green on GitHub before each task is marked done.

## Review focus

These are inputs the design implies but doesn't spell out. Each one has a test in the task named in brackets.

1. **The Recycle Bin would delete permanently.** This happens when the bin is turned off for a drive, the item is bigger than the bin, or the item is on a network or removable drive. The item must be skipped and called out, never deleted. Pre-checks catch the known cases. A guard inside the Windows call refuses any item Windows says it can't recycle. [Task 9]
2. **A move across drives where one copy fails partway,** because of a locked file or a full disk. No original may be removed. [Task 10]
3. **Things change between the scan and the clean-up:** an item is deleted, renamed or in use. Each is reported ("Not found", "In use"), the rest carries on, and everything is logged. [Tasks 9, 10]
4. **OneDrive online-only files and hard links in the duplicate search.** Online-only files are never downloaded. Two hard links to one file are never offered as duplicates, because removing one frees nothing. [Task 3]
5. **Overlapping picks:** a folder and something inside it, or one file in two suggestion groups. It is acted on once and its size is counted once. [Tasks 6, 8]
6. **A bad or interrupted update download:** the connection drops, the file is damaged, or GitHub's reply is garbled. Nothing gets installed, no half-file is left behind, and you get **Try again**. [Task 13]

---

### Task 1: CI, installer and draft releases

**Files:**
- Create: `.github/workflows/ci.yml`, `installer/ByteBough.iss`, `installer/build-installer.ps1`
- Modify: `.gitignore` (ignore `artifacts/`) and `Directory.Build.props` (`<Version>0.0.0-dev</Version>` as the default)

**`build-installer.ps1 -Version <x.y.z>`** is used by CI and on this PC. It runs two steps:
1. `dotnet publish src/ByteBough.App -c Release -r win-x64 --self-contained -p:Version=<x.y.z> -o artifacts/publish`. No trimming, because WinUI doesn't support it.
2. Inno Setup's `ISCC.exe` with `/DAppVersion=<x.y.z>`, producing `artifacts/ByteBough-Setup.exe`.

It finds `ISCC.exe` on `PATH` or in `Program Files (x86)\Inno Setup 6`, and stops with a clear message if it's missing.

**`ByteBough.iss`:**

| Setting | Value |
|---|---|
| AppName | `ByteBough` |
| AppPublisher | `Koocies` |
| AppId | a fixed GUID |
| AppVersion | from the `/D` define |
| DefaultDirName | `{autopf}\ByteBough` |
| PrivilegesRequired | `lowest` |
| PrivilegesRequiredOverridesAllowed | `dialog` |
| ArchitecturesAllowed / ArchitecturesInstallIn64BitMode | `x64compatible` |
| MinVersion | `10.0.17763` |
| SetupIconFile | the app's `ByteBough.ico` |
| UninstallDisplayIcon | `{app}\ByteBough.exe` |
| WizardStyle | `modern` |
| OutputBaseFilename | `ByteBough-Setup` |

It also adds:
- a Start-menu icon
- an optional desktop icon, unticked by default
- "Launch ByteBough" on the last page

`%LOCALAPPDATA%\ByteBough` is never touched.

**`ci.yml`** runs on every push, on `v*` tags and on pull requests. The top level grants `permissions: contents: read`. Action versions are pinned to their current major version, checked when I write the file. It has three jobs:

| Job | Runs on | Steps |
|---|---|---|
| `tests-linux` | `ubuntu-latest` | checkout, then `docker compose -f docker/compose.yaml run --rm tests` |
| `windows` | `windows-latest` | checkout; `setup-dotnet` using `global.json`; `dotnet build -c Release`; `dotnet test -c Release`; install Inno Setup with `choco` if `ISCC` is missing; `build-installer.ps1`; upload the `ByteBough-Setup` artifact |
| `release` | only for `v*` tags | needs both jobs; `permissions: contents: write`; downloads the artifact; `gh release create <tag> ByteBough-Setup.exe --draft --title "ByteBough <x.y.z>" --generate-notes` |

The version comes from the tag (`v0.1.0` → `0.1.0`). Other builds use `0.0.0-ci.<run number>`.

- [ ] Write the three files. Ask you before installing Inno Setup on this PC with `winget install JRSoftware.InnoSetup`. If you'd rather not, I only test through CI.
- [ ] If Inno Setup is installed: run `build-installer.ps1 -Version 0.1.0-local`. Expect `artifacts/ByteBough-Setup.exe`. With your OK, install it for your user only, open ByteBough from the Start menu, then uninstall it and check `%LOCALAPPDATA%\ByteBough` is still there.
- [ ] **Gate:** if the self-contained WinUI publish doesn't start (missing XAML resources, for example), fix that before going further. If that fails, stop and bring you options.
- [ ] Commit: `Add CI workflow, Inno Setup installer and draft releases from version tags`
- [ ] Push `phase-2` to GitHub. Both jobs must be green, and the `ByteBough-Setup` artifact must download and install.
- [ ] **Ask you:** "Merge Task 1 into main and tag v0.1.0?" On yes: push `main` and the tag, check the draft release has the `.exe`, and tell you where to press Publish.

### Task 2: Known folders, last-opened dates, saved results v2

**Files:**
- Modify in Core:
  - `Scanning/ScanNode.cs`: add `DateTime LastAccessUtc`, set from `DirectoryEntry.LastAccessUtc`
  - `Scanning/DirectoryWalker.cs`
  - `Scans/ScanResultFile.cs`: `CurrentVersion = 2`
  - `Labels/KnownFolders.cs`: add `Desktop, Documents, Pictures, Music, Videos`
  - `Labels/LabelEngine.cs`
- Modify in Windows: `Folders/KnownFoldersProvider.cs`
- Create in Windows: `Folders/LastAccessTracking.cs`, with `static bool IsTracked()`. It reads `NtfsDisableLastAccessUpdate` under `HKLM\SYSTEM\CurrentControlSet\Control\FileSystem`; low bit 1 means not tracked.
- Tests:
  - `ScanResultFileTests`
  - `LabelEngineTests`
  - `DirectoryWalkerTests`
  - `KnownFoldersProviderTests`
  - `Folders/LastAccessTrackingTests` (Windows; it only reads the value)

- [ ] Write the failing tests:
  - `Last_access_is_kept_from_the_listing`
  - `Version_2_round_trips_last_access`
  - `Version_1_file_still_opens_with_last_access_equal_to_last_write` (uses a v1 file written by a test helper)
  - `Known_folders_themselves_cant_be_ticked`: Downloads itself gets `Selectable = false` with the reason "Windows uses this folder. You can tick what's inside it.", and a file inside Downloads stays selectable
  - `Drive_root_and_user_folder_cant_be_ticked`
  - `Provider_returns_desktop_and_documents`
- [ ] Run them and confirm they FAIL. Implement. Run `dotnet test` and Docker, and confirm they PASS.
- [ ] Commit: `Keep last-opened dates, protect Windows' own folders from ticking, saved results v2`

### Task 3: Duplicate finder

**Files:**
- Create in Core: `Suggestions/IFileContents.cs`, `Suggestions/DuplicateFinder.cs`, `Suggestions/DuplicateGroup.cs`
- Create in Windows: `Files/NoRecallFileContents.cs`. It opens a file with `CreateFileW` and `FILE_FLAG_OPEN_NO_RECALL | FILE_FLAG_SEQUENTIAL_SCAN`, sharing read, write and delete, so an online-only file is never downloaded.
- Tests: `Suggestions/DuplicateFinderTests.cs` (Core, with a `FakeContents` in `Fakes/`) and `Files/NoRecallFileContentsTests.cs` (Windows, temp folder)
- Add `System.IO.Hashing` to `Directory.Packages.props` and Core.

**Produces:**
```csharp
public interface IFileContents { Stream OpenRead(string path); }  // must never download an online-only file
public sealed record DuplicateGroup(long SizeEach, ScanNode Keep, IReadOnlyList<ScanNode> Remove);
public readonly record struct DuplicateProgress(long BytesHashed, long BytesToHash);
public sealed class DuplicateFinder(IFileContents contents, KnownFolders folders)
{
    Task<IReadOnlyList<DuplicateGroup>> FindAsync(ScanNode root, IProgress<DuplicateProgress>? progress, CancellationToken ct);
}
```
**Rules:**
- A file is a candidate only if all of these hold:
  - its label is Your files
  - `SizeOnDisk >= 1_048_576`
  - `SizeOnDisk > 0`, which leaves out a second hard link
  - it is not online-only: none of the Offline, `RecallOnOpen` (0x40000) or `RecallOnDataAccess` (0x400000) attributes
- Candidates are matched in three rounds: same `LogicalSize`, then the xxHash128 of the first and last 64 KB, then the full-file xxHash128.
- A file that can't be read drops out of its group.
- Which copy is kept follows call 7.
- Groups are sorted by bytes saved, largest first.

- [ ] Write the failing tests:
  - `Identical_files_are_grouped_and_one_is_kept`
  - `Same_size_files_differing_in_the_middle_are_not_duplicates`
  - `Files_under_1_MB_are_ignored`
  - `Online_only_files_are_never_opened` (`FakeContents` throws if asked)
  - `Second_hard_link_is_not_a_duplicate`
  - `Copy_outside_Downloads_is_kept`: Pictures\2026\IMG_2041.jpg is kept and the 2 copies in Downloads are removed
  - `Copy_without_a_copy_marker_is_kept`: Downloads\ubuntu-24.04.iso is kept over Desktop\ubuntu-24.04 (1).iso
  - `Unreadable_file_drops_out_of_its_group`
  - `Cancel_stops_hashing`
  - Windows: `Reads_a_temp_file`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Commit: `Find duplicate files by contents without downloading online-only files`

### Task 4: Likely-versions grouper

**Files:** Core `Suggestions/VersionGrouper.cs` and `Suggestions/VersionGroup.cs`, with tests in `Suggestions/VersionGrouperTests.cs`

**Produces:**
```csharp
public sealed record VersionGroup(string Folder, ScanNode Newest, IReadOnlyList<ScanNode> Older); // Older: oldest first
public static class VersionGrouper
{
    string BaseName(string fileName);                 // "report_v12.docx" -> "report.docx"
    IReadOnlyList<VersionGroup> Find(ScanNode root);
}
```
**How `BaseName` works:** lower-case the name, keep the extension, and remove the version markers at the end of the name, repeatedly. Then trim leftover `_`, `-`, `.` and spaces. The markers are:
- `_v12`, ` v2` and `-v3`
- `(1)`
- `- Copy` and `copy`
- `final`, `final2` and `_real`
- dates: `2026-01-05`, `20260105`, `2026_01_05` and `05-01-2026`

A base shorter than 2 characters doesn't group.

**Grouping:** files are grouped when all of these hold:
- they sit directly in the same folder
- they have the same base and extension
- there are at least 2 of them
- their label is Your files

The newest is the latest last-changed date.

- [ ] Write the failing tests:
  - `Report_v1_to_v13_keeps_v13` (12 older)
  - `Resume_final_variants_group`: Resume_final.pdf, Resume_final2.pdf and Resume_FINAL_real.pdf
  - `Copy_markers_group`: photo.jpg, photo (1).jpg and photo - Copy.jpg
  - `Dated_names_group`
  - `Different_extensions_dont_group`
  - `Different_folders_dont_group`
  - `Plain_numbers_are_not_versions`: invoice_1001.pdf and invoice_1002.pdf
  - `App_data_is_ignored`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Commit: `Group likely versions of the same file by name and date`

### Task 5: Old downloads and installers you already have

**Files:** Core `Suggestions/OldDownloadsFinder.cs`, with tests in `Suggestions/OldDownloadsFinderTests.cs`

**Produces:**
```csharp
public sealed record OldDownloads(IReadOnlyList<ScanNode> Installers, IReadOnlyList<ScanNode> OtherOld,
    DateTime Cutoff, bool UsesLastOpened);
public static class OldDownloadsFinder
{
    OldDownloads Find(ScanNode root, KnownFolders folders, IReadOnlyList<InstalledApp> apps, DateTime nowUtc, bool lastAccessTracked);
    string? InstalledAppFor(string installerFileName, IReadOnlyList<InstalledApp> apps); // "SteamSetup.exe" -> "Steam"
}
```
**Rules:**
- Only items directly inside Downloads count, files and folders alike.
- **Which date counts:** last opened if Windows tracks it, otherwise last changed. A folder uses the newest date of anything inside it.
- **Old** means that date is before `nowUtc.AddMonths(-12)`.
- **An installer** is a `.exe`, `.msi`, `.msix`, `.msixbundle` or `.appx` file whose name matches an installed app. Installers count at any age.
- **Matching an installer to an app:**
  1. Drop the extension.
  2. Cut the name at the first version number.
  3. Drop the words setup, installer, install, win64, win32, x64, x86, amd64, 64bit, 32bit, online, offline and web.
  4. What's left must be at least 3 letters.
  5. It must equal the first word of an installed app's name, case-insensitive.

- [ ] Write the failing tests:
  - `SteamSetup_matches_Steam`
  - `Vlc_installer_matches_VLC_media_player` (vlc-3.0.21-win64.exe)
  - `Unknown_installer_is_not_matched`
  - `Installer_counts_even_when_recent`
  - `Opened_11_months_ago_is_not_old`
  - `Opened_13_months_ago_is_old`
  - `Uses_last_changed_when_last_opened_isnt_tracked`
  - `Folder_age_is_its_newest_file`
  - `Items_outside_Downloads_are_ignored`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Commit: `Find old downloads and installers for apps you already have`

### Task 6: Suggestion groups, wording and ticks (Core)

**Files:**
- Create in Core: `Suggestions/SuggestionsBuilder.cs`, `Suggestions/SuggestionGroup.cs`, `Suggestions/SuggestionTicks.cs`, `Suggestions/SuggestionLabels.cs`
- Modify:
  - `Labels/rules.json` (version 2: cache rules gain `"name"` and an optional `"note"`)
  - `Labels/PathRule.cs`
  - `Labels/LabelKind.cs`: add `Duplicate`, `LikelyVersion` and `OldDownload`
- Tests: `Suggestions/SuggestionsBuilderTests.cs`, `Suggestions/SuggestionTicksTests.cs`, `Suggestions/SuggestionLabelsTests.cs`, `Labels/RuleSetTests.cs`

**Produces:**
```csharp
public enum SuggestionKind { SafeCaches, Duplicates, LikelyVersions, OldDownloads, LargestFiles }
public sealed record SuggestionItem(string Title, string Detail, IReadOnlyList<ScanNode> Nodes, long Size);
public sealed record SuggestionGroup(SuggestionKind Kind, string Chip, string Description, IReadOnlyList<SuggestionItem> Items, long Size);
public sealed record SuggestionsResult(string RootPath, IReadOnlyList<SuggestionGroup> Groups, long CouldFree);
public sealed record SuggestionInputs(KnownFolders Folders, IReadOnlyList<InstalledApp> Apps, DateTime NowUtc,
    bool LastAccessTracked, IReadOnlyList<DuplicateGroup>? Duplicates); // null = duplicate search not finished
public static class SuggestionsBuilder { SuggestionsResult Build(ScanNode root, SuggestionInputs inputs); }
public sealed class SuggestionTicks { void Tick(SuggestionItem item); void Untick(SuggestionItem item); bool IsTicked(SuggestionItem item);
    int Count; long TotalSize; IReadOnlyList<ScanNode> Nodes; } // Count = ticked items; TotalSize counts each node once
public static class SuggestionLabels { void Apply(SuggestionsResult result); } // relabels suggested "Your files" nodes for Explorer
```
**Explorer labels (call 13):** only nodes labeled Your files are relabeled, and they stay selectable. The kept copy and the newest version keep Your files.

| Chip | Reason |
|---|---|
| Duplicate | "Same contents as Pictures\2026\IMG_2041.jpg, which is kept." |
| Likely version | "Looks like an older version of report_v13.docx." |
| Old download | "In Downloads and not opened since before Dec 2025." For an installer: "Installer for Steam, which is already installed." |

**Wording, copied from the design:**

| Group | Chip | Description | Each item |
|---|---|---|---|
| Safe caches | Safe caches | Apps rebuild these when needed | the rule's name ("npm cache"). Detail: the rule's note if it has one ("Close Chrome first. Signed-in sites stay signed in"), otherwise the path. Temp is "Windows temp files" with the detail "`<path>` · older than 7 days", and holds only the items in Temp whose newest date is over 7 days old. |
| Duplicates | Duplicates | Exact copies, matched by file contents | "ubuntu-24.04.iso (2 copies)". Detail: "Keeping Downloads\ubuntu-24.04.iso · removing Desktop\ubuntu-24.04 (1).iso". When several copies sit in one folder: "Keeping Pictures\2026 · removing 2 copies in Downloads". Paths are relative to your user folder. |
| Likely versions | Likely versions | Guessed from names and dates. Check before removing | "report_v1.docx … report_v12.docx" when there are 3 or more; "a, b" when there are 2. Detail: "Keeping the newest: report_v13.docx (Nov 30)". |
| Old downloads | Old downloads | In Downloads and not opened in over a year (or "not changed", call 10) | "18 installers for apps you already have", detail "e.g. SteamSetup.exe, vlc-3.0.21-win64.exe". "311 other files", detail "Last opened before Dec 2025 · review in Explorer". |
| Largest files | Largest files | Your biggest files. Only you know if you still need them | the file name. Detail: its folder. |

**More rules:**
- Header: "Suggestions for C:\", "Nothing is selected until you tick it. System files never show up here." and "You could free up to 43 GB".
- `CouldFree` adds up every node in every group except Largest files, counting each node once.
- Any node that `Selection.CanSelect` rejects is dropped, so System items never show.
- Empty groups are hidden.

- [ ] Write the failing tests:
  - `Could_free_counts_each_node_once`
  - `System_items_never_appear`
  - `Temp_items_newer_than_7_days_are_left_out`
  - `Empty_groups_are_hidden`
  - `Version_title_shows_first_and_last`
  - `Duplicate_detail_names_the_kept_copy`
  - `Old_downloads_wording_when_last_opened_isnt_tracked`
  - `Largest_files_skips_files_already_suggested`
  - `Ticking_two_items_that_share_a_file_counts_it_once`
  - `Unticking_one_of_them_keeps_the_shared_file_ticked`
  - `Rules_v2_have_a_name_for_every_cache_rule`
  - `Suggested_files_get_the_matching_label_and_reason`
  - `Kept_copy_and_newest_version_stay_your_files`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Commit: `Build suggestion groups with the design's wording, and label them for Explorer`

### Task 7: Suggestions page and the playground tool

**Files:**
- Create in App: `ViewModels/SuggestionsViewModel.cs`, `ViewModels/SuggestionGroupViewModel.cs`, `Views/SuggestionsPage.xaml(.cs)`
- Modify in App:
  - `Services/NavigationService.cs`: Suggestions shows the real page
  - `Services/AppState.cs`: caches the suggestions for each scan
  - `Services/ScanService.cs`: right after a scan, builds the quick groups and applies `SuggestionLabels`
  - `Controls/LabelChip.xaml.cs`: colors for the three new chips, taken from the Suggestions design (Duplicate blue, Likely version purple, Old download amber)
  - `Views/ExplorerPage.xaml`: shows **See suggestions**
  - `App.xaml.cs`: wires in `NoRecallFileContents` and `DuplicateFinder`
- Create: `tools/make-playground.cs`, a .NET 10 file-based app you run with `dotnet run tools/make-playground.cs`

**The playground** is `%USERPROFILE%\ByteBough-Playground`. (It started in `%TEMP%`, but ByteBough labels everything there "Windows temp files", which hid the other groups; moved on the owner's call.) The tool leaves a hidden `.bytebough-playground` marker in it and won't reset a folder of that name without the marker. It holds:
- `report_v1.docx` … `report_v13.docx` with spread-out dates
- the Resume variants
- photo copies with "(1)" and "- Copy"
- three 3 MB duplicate files across `Downloads\`, `Desktop\` and `Pictures\`
- a 200 MB file
- files dated two years back

Running the tool again resets the playground. It refuses to touch any other folder.

**Builds:** the page from `4-suggestions.png`:
- the filter chips, starting with "All · 43 GB"
- one card per group, with a group checkbox and item checkboxes
- the footer "5 items selected · 10.7 GB" with **Clean up…**

The other groups appear at once. Duplicates show "Looking for duplicates… 4.1 GB of 12 GB" with **Cancel** until the search finishes. If you cancel, the card says "Stopped" and offers **Look again**.

With no scan yet, the page says "Scan a drive or folder first" and offers a button to Home.

- [ ] Write the playground tool. Run it twice and check the second run resets the playground.
- [ ] Build the page. Open Suggestions for a scan of the playground and for a real read-only scan of C:\. Check the new chips in Explorer. Take screenshots and compare them with the design.
- [ ] Commit: `Add the Suggestions page, Explorer's new labels and the playground tool`

**How you'll see it:** scan C:\, then click Suggestions.

### Task 8: Clean-up plan, wording, log, tree update and development lock (Core)

**Files:** Core `Cleanup/` holds the types below, with tests in `Cleanup/*Tests.cs`. The Core test `TempFolder` moves under `%TEMP%\ByteBough.Tests`.

**Produces:**
```csharp
public enum CleanupDestination { RecycleBin, Folder }
public sealed record CleanupItem(string Title, IReadOnlyList<ScanNode> Nodes, long Size);       // one row in review and result
public sealed record CleanupPlan(IReadOnlyList<CleanupItem> Items, CleanupDestination Destination, string? Folder);
public static class CleanupPlanner
{
    IReadOnlyList<CleanupItem> FromSelection(Selection selection);                  // Explorer: one item per ticked node
    IReadOnlyList<CleanupItem> FromTicks(SuggestionTicks ticks);                    // Suggestions: one item per ticked suggestion
    // Both drop unselectable nodes and nodes inside another node of the plan, and count each node once.
    string? CheckFolder(CleanupPlan plan);  // "Pick a folder that isn't inside one of the items you're moving." etc.
}
public enum PrecheckProblem { None, Gone, TooBigForRecycleBin, NoRecycleBinOnDrive, NetworkDrive, NotEnoughSpace }
public sealed record Precheck(CleanupItem Item, PrecheckProblem Problem);
public interface ICleanupPrechecks { IReadOnlyList<Precheck> Check(CleanupPlan plan); }
public enum OutcomeKind { Recycled, Moved, CopiedOriginalKept, SkippedTooBig, SkippedNoRecycleBin, SkippedNetworkDrive,
    SkippedNeedsAdmin, InUse, NotFound, Failed, Blocked, Cancelled }
public sealed record ItemOutcome(CleanupItem Item, string Path, OutcomeKind Kind, long Size, string? NewPath = null, string? Detail = null);
public readonly record struct CleanupProgress(int Done, int Total, string CurrentTitle);
public interface ICleanupExecutor { Task<IReadOnlyList<ItemOutcome>> RunAsync(CleanupPlan plan, IProgress<CleanupProgress> progress, CancellationToken ct); }
public sealed record CleanupLogEntry(DateTime Utc, string Batch, string Action, string Path, string? To, long Size, string Result, string? Detail);
public sealed class CleanupLog(string appDataFolder) { void Append(CleanupLogEntry e); IReadOnlyList<CleanupLogEntry> ReadAll(); } // cleanup-log.jsonl
public sealed class CleanupLock { static CleanupLock Development(string profilePath, string tempPath); static CleanupLock None { get; } bool Allows(string path); }
public static class TreeUpdate { void Remove(ScanNode node); } // drops it from its parent and subtracts sizes and counts up the tree
public static class CleanupWording { /* every string below */ }
```
**Wording, exactly:**

| Where | Recycle Bin | Folder |
|---|---|---|
| Step 1 | "Step 1 of 2" · "Clean up 5 items (10.7 GB)" · "Untick anything you want to keep" · "Where should they go?" · "Move to Recycle Bin" with " · you can restore them later" | "Move to another folder" · "Choose folder…" |
| Problem | "old-backup.vhdx (18 GB) is too big for the Recycle Bin. It will be skipped, not deleted permanently." with the button "Skip it". Other problems: "… is on a drive without a Recycle Bin. …", "… is on a network drive. …", "… no longer exists." | "There isn't enough free space in E:\Archive (needs 10.7 GB)." |
| Step 2 | "Step 2 of 2" · "Move 5 items (10.7 GB) to the Recycle Bin?" · "They stay in the Recycle Bin until you empty it, so you can still restore them." · "Every change is written to History." · Back / "Yes, move to Recycle Bin" | "Move 5 items (10.7 GB) to E:\Archive?" · "Moves to another drive copy everything first, and remove the originals only after every copy succeeds." · Back / "Yes, move them" |
| Result | "Freed 10.7 GB on C:" · "5 items moved to the Recycle Bin · 1 skipped" · "The green part is what you freed. Space comes back fully once you empty the Recycle Bin." | "Moved 10.7 GB to E:\Archive" · "5 items moved · 1 skipped" |
| Result, nothing done | "Nothing was cleaned up" · "5 items skipped" | When a copy failed: "Nothing was moved" · "One copy failed, so every original was kept. 3 copies are in E:\Archive." |
| Chips | "In Recycle Bin" · "Moved" · "Copied, original kept" · "Skipped: too big for Recycle Bin" · "Skipped: no Recycle Bin on this drive" · "Skipped: network drive" · "Skipped: needs admin" · "In use" · "Not found" · "Failed" · "Blocked: development build" · "Cancelled" | |

- The item count and size in Step 2 cover only the items still ticked with no problem.
- An item with a problem that's still ticked at Step 2 isn't acted on. It appears on the Result page with its skip chip, as `old-backup.vhdx` does in the design. **Skip it** simply unticks it.
- `NotEnoughSpace` keeps **Continue** disabled until you untick items or pick another folder.
- Singular forms: "1 item", "Move 1 item (6.1 GB) to the Recycle Bin?".

**`CleanupLock.Development(profile, temp)`** allows only paths under `profile\ByteBough-Playground` and `temp\ByteBough.Tests`.

- [ ] Write the failing tests:
  - `Item_inside_another_item_is_counted_once`
  - `Unselectable_nodes_never_enter_a_plan`
  - `Folder_inside_a_moved_item_is_refused`
  - every wording row above, including the singular forms
  - `Step_2_total_leaves_out_skipped_items`
  - `Result_wording_when_a_copy_failed`
  - `Log_writes_one_json_line_per_entry`
  - `Log_skips_a_corrupt_line_when_reading`
  - `Removing_a_node_updates_every_ancestor`
  - `Development_lock_allows_only_the_playground_and_test_folders`
  - `Development_lock_refuses_a_sneaky_path`: `..\` and `ByteBough-Playground-evil` are both refused
  - `No_lock_allows_any_path`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Commit: `Add the clean-up plan, wording, log, tree update and development lock`

### Task 9: Recycle Bin pre-checks and executor (Windows)

**Files:**
- Create in Windows:
  - `Cleanup/RecycleBinPrechecks.cs`
  - `Cleanup/RecycleBinExecutor.cs`
  - `Cleanup/FileOperationSink.cs`
  - `Cleanup/IVolumeInfo.cs` and `Cleanup/VolumeInfo.cs`
  - additions to `Interop/NativeMethods.cs` and the COM interfaces for `IFileOperation`
- Tests in Windows.Tests: `Cleanup/RecycleBinPrechecksTests.cs`, `Cleanup/RecycleBinExecutorTests.cs`

**Produces:**
```csharp
public interface IVolumeInfo { string VolumeId(string path); long FreeBytes(string folder); } // GetVolumePathNameW + GetVolumeNameForVolumeMountPointW
public sealed class RecycleBinPrechecks(IVolumeInfo volumes) : ICleanupPrechecks;
public sealed class RecycleBinExecutor(CleanupLock cleanupLock, CleanupLog log) : ICleanupExecutor;
```

**Pre-checks**, per item:
- **Gone:** the item no longer exists.
- **NetworkDrive:** a UNC path or a network drive.
- **NoRecycleBinOnDrive:** a removable drive, or `NukeOnDelete = 1` in that volume's key under `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\{volume GUID}`.
- **TooBigForRecycleBin:** the item's size is larger than the `MaxCapacity` in that key (MB).
- If the key is missing, the size check is skipped and the guard below still protects.

**The executor:**
- Runs `IFileOperation` on its own STA thread so the window stays responsive.
- Flags: `FOFX_RECYCLEONDELETE | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOF_WANTNUKEWARNING`.
- **The guard:** in `PreDeleteItem`, if Windows doesn't set `TSF_DELETE_RECYCLE_IF_POSSIBLE`, the item would be deleted permanently. The sink refuses it, and its outcome is `SkippedNoRecycleBin`.
- Each item is checked again just before it runs: it still exists, and `CleanupLock` allows it (otherwise it is `Blocked`).
- `PostDeleteItem` turns each result into an outcome. Access denied becomes `SkippedNeedsAdmin` and a sharing violation becomes `InUse`. The log line is appended right away.
- Cancel stops before the next item.

- [ ] Write the failing tests, in temp folders only:
  - `Recycles_a_file_and_a_folder` (they're gone from disk)
  - `Missing_item_is_not_found_and_the_rest_continue`
  - `Locked_file_is_in_use_and_the_rest_continue`
  - `Path_outside_the_lock_is_blocked_and_untouched`
  - `Every_outcome_is_logged`
  - `Prechecks_flag_a_network_path`
  - `Prechecks_flag_a_missing_item`
- [ ] **Prove the guard:** `Drive_without_a_Recycle_Bin_skips_instead_of_deleting` maps a temp folder to a spare drive letter with `subst` and removes the mapping afterwards. It checks the file still exists and the outcome is `SkippedNoRecycleBin`. **Gate:** if `subst` doesn't reproduce the "would delete permanently" case, I'll test the guard by calling the sink directly with and without the flag, and tell you.
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS.
- [ ] Commit: `Send items to the Recycle Bin, skipping anything Windows would delete permanently`

### Task 10: Move to a folder (Windows)

**Files:** `Cleanup/MoveExecutor.cs` and `Cleanup/MovePrechecks.cs` in Windows, with tests in `Cleanup/MoveExecutorTests.cs`. It uses `IVolumeInfo` from Task 9.

**Produces:**
```csharp
public sealed class MoveExecutor(IVolumeInfo volumes, CleanupLock cleanupLock, CleanupLog log) : ICleanupExecutor;
public sealed class MovePrechecks(IVolumeInfo volumes) : ICleanupPrechecks; // Gone, NotEnoughSpace (copy moves only)
```
**Same volume:** rename. The name gets " (2)", " (3)" and so on on a clash, and nothing is overwritten.

**Different volume:**
1. Copy every item, keeping dates and attributes.
2. Check each copy: every file's length matches, and every folder has the same number of files.
3. **Only if every item copied and checked out, remove the originals.**
4. If anything failed, no original is touched. Items whose copy worked become `CopiedOriginalKept`, and the failed ones become `Failed` with the reason.

- [ ] Write the failing tests, in temp folders, using a fake `IVolumeInfo` to force the copy path on one drive:
  - `Same_drive_move_is_a_rename`
  - `Name_clash_gets_a_number_and_nothing_is_overwritten`
  - `Cross_drive_move_copies_then_removes_originals`
  - `If_one_copy_fails_no_original_is_removed` (one file locked)
  - `Not_enough_space_is_caught_before_anything_moves`
  - `Path_outside_the_lock_is_blocked_and_untouched`
  - `Every_outcome_is_logged`
  - `Real_second_drive_move`: runs only when `BYTEBOUGH_TEST_SECOND_DRIVE` is set. CI sets it to `D:\bb-tests` on the runner. It never runs on your PC unless you set it.
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS. CI must be green, including the second-drive test.
- [ ] Commit: `Move items to a folder, removing originals only after every copy succeeded`

### Task 11: Review dialog, confirmation, progress and Result page

**Files:**
- Create in App:
  - `Views/CleanupReviewDialog.xaml(.cs)`, one `ContentDialog` with a step 1 and a step 2 (WinUI shows only one dialog at a time)
  - `ViewModels/CleanupReviewViewModel.cs`
  - `Services/CleanupService.cs`, which picks the executor and pre-checks, runs them, then calls `TreeUpdate`, re-saves the scan results and clears the ticks
  - `Views/CleanupResultPage.xaml(.cs)` and `ViewModels/CleanupResultViewModel.cs`
- Modify:
  - `ExplorerViewModel` and `ExplorerPage.xaml`: **Clean up…** is enabled when something is ticked
  - `SuggestionsViewModel`
  - `App.xaml.cs`: `CleanupLock.Development` in Debug and `CleanupLock.None` in Release, via `#if DEBUG`
  - `UpdateViewModel`: **Update now** is disabled while a clean-up runs (call 31)

**Builds:**
- **Step 1** as in `5-cleanup-review.png`:
  - item checkboxes, with the sizes of items that have a problem shown in amber
  - the destination radios and the folder picker
  - one warning per problem, each with **Skip it**
  - **Continue** is enabled only when at least one item is ticked and, for a folder, a valid folder is picked
- **Step 2** as in `5b-cleanup-confirm.png`.
- **While it runs:** "Moving 3 of 5 · npm cache" with **Cancel**. Items already done stay done.
- **The Result page** as in `6-cleanup-result.png`:
  - the drive bar shows free space before and after
  - the outcome chips
  - **Back to Explorer**, plus **Open Recycle Bin** or **Open folder**

- [ ] Build it. In a Debug build, run the whole flow **on the playground only**:
  - send items to the Recycle Bin
  - move items to `%USERPROFILE%\ByteBough-Playground\Moved`
  - a locked file shows "In use"
  - an item outside the playground shows "Blocked: development build" and is untouched
  - Explorer updates without a rescan
  - `cleanup-log.jsonl` has a line for every item

  Take screenshots and compare them with the three designs.
- [ ] Commit: `Add the clean-up review, confirmation, progress and Result page`

### Task 12: Phase 2 check-up

**Files:**
- Modify: `README.md` (install from Releases, the SmartScreen note, how to make a release, the playground tool)
- Create: `docs/plans/phase-2-rulings.md` (every ruling I make during the build)

- [ ] Run `dotnet build` (0 warnings), `dotnet test` and Docker. CI must be green on `phase-2`.
- [ ] Search the code: `File.Delete` and `Directory.Delete` on user paths appear only in `MoveExecutor`'s remove-after-copy.
- [ ] Walk through the whole app on the playground: scan it, check Suggestions, clean up to the Recycle Bin and to a folder, check the Result page, then restart and reopen the saved scan. Also scan C:\ and look at Suggestions without cleaning anything.
- [ ] Commit: `Phase 2 wrap-up: playground tool, release docs and rulings`
- [ ] **Ask you:** "Merge phase-2 into main and tag v0.2.0?" On yes: push `main` and the tag, and check the draft release has the new `ByteBough-Setup.exe` and its `.sha256`.

### Task 13: Check for updates and install them

Built right after Task 2 and released as `v0.1.1` (see "When you get the .exe"). Calls 25–31 apply.

**Files:**
- Create in Core, `Updates/`:
  - `AppVersion.cs`: `public readonly record struct AppVersion(int Major, int Minor, int Patch, string? Prerelease) : IComparable<AppVersion>`, with `static bool TryParse(string? text, out AppVersion version)` (an optional leading `v`; `+build` text ignored) and `bool IsDevelopmentBuild` (true only for `0.0.0-dev`)
  - `UpdateFinder.cs`: `static UpdateCheckResult Find(string releasesJson, AppVersion installed)`. The result is up to date, an `UpdateOffer`, a development build, or a failed check with its message. It never throws on a bad reply.
  - `UpdateOffer.cs`: `sealed record UpdateOffer(AppVersion Version, Uri InstallerUrl, Uri HashUrl, Uri ReleasePage, long InstallerSize, IReadOnlyList<ReleaseNote> Notes)` and `sealed record ReleaseNote(AppVersion Version, string Text)`
  - `Sha256File.cs`: `static string? ParseHash(string text)`
  - `UpdateDownloader.cs`: `UpdateDownloader(HttpClient http)` with `Task<string> DownloadAsync(UpdateOffer offer, string folder, IProgress<DownloadProgress>? progress, CancellationToken ct)`. It returns the checked installer's path, or throws `UpdateDownloadException` carrying the message to show.
  - `ReleaseNotesText.cs`: `static string ToPlainText(string markdown)`
  - `UpdateInstall.cs`: `static InstallKind Detect(string appFolder, bool hasUninstaller, string programFilesFolder)` (`PerUser`, `AllUsers`, `NotInstalled`) and `static string Arguments(InstallKind kind)`
  - `UpdatePrompt.cs`: `static bool ShouldOpenDialog(AppVersion offered, AppVersion? putOff, bool manual)`
- Modify Core: `Settings/AppSettings.cs` gains `bool CheckForUpdates = true`.
- Create in App:
  - `Services/UpdateService.cs`: the `HttpClient`, the 5-second and 6-hour timers, and starting the installer
  - `ViewModels/UpdateViewModel.cs`
  - `Views/UpdateDialog.xaml(.cs)`
- Modify App:
  - `MainWindow.xaml`: the update card in the sidebar's footer
  - `SettingsPage.xaml` and `SettingsViewModel`: an **Updates** card
- Modify:
  - `installer/ByteBough.iss`: when Setup is run with `/RELAUNCH=1`, it opens ByteBough after installing, as the normal user and never elevated
  - `.github/workflows/ci.yml`: the release job runs `sha256sum ByteBough-Setup.exe > ByteBough-Setup.exe.sha256` and attaches both files
  - `docs/design.md`: the privacy line and the Settings list
- Create: `tools/fake-update-feed.cs`, a small local web server for the end-to-end test
- Tests: `tests/ByteBough.Core.Tests/Updates/`

**How the check works:**
- `GET https://api.github.com/repos/draymcfarlane/ByteBough/releases?per_page=30`, with `User-Agent: ByteBough/<version>` and a 15-second timeout. Nothing else is sent.
- From the reply, ignore drafts, pre-releases and tags that aren't a version.
- A release counts only if it has both `ByteBough-Setup.exe` and `ByteBough-Setup.exe.sha256`, and both download links start with `https://github.com/draymcfarlane/ByteBough/releases/download/`.
- Offer the newest one above the installed version. The notes cover every newer release, newest first.
- **Test feed:** `BYTEBOUGH_UPDATE_FEED` replaces the address, but only if it is `http://localhost` or `http://127.0.0.1`. Its files must then come from that same address.

**How the install works:**
- Fetch the `.sha256` first. Then stream the installer to `%TEMP%\ByteBough-Update\ByteBough-Setup-<version>.exe.part`, hashing it as it downloads.
- If the hash matches, rename it to `.exe`. If not, delete it: "The download didn't match the release, so it wasn't installed. Try again."
- Cancelling or a dropped connection also deletes the `.part`. Older files in that folder are cleared before each download; it holds only ByteBough's own downloads.
- Run it with `/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RELAUNCH=1`, plus `/CURRENTUSER` or `/ALLUSERS` from `UpdateInstall.Detect`. Then ByteBough exits.
- **Which scope:** with no `unins000.exe` next to `ByteBough.exe`, the copy wasn't installed by Setup, so it gets **Open release page**. Under Program Files means everyone; anywhere else means the current user.

**Wording:**
- **Dialog** (a `ContentDialog`):
  - title "A new version is ready", then "Version 0.2.0 is out. You have version 0.1.1."
  - **What's new** with the notes as plain text, and a **Release page** link
  - **Later** / **Update now**
  - while downloading: "Downloading… 23.4 MB of 68.4 MB", a progress bar and **Cancel**
  - then: "Installing. ByteBough will close and open again in a moment."
  - on failure: "Couldn't download the update. Check your connection and try again." with **Try again**
- **Sidebar card**, shown only when an update is found: "Update available", "v0.2.0 is ready to install", **Update** and **What's new**. While downloading it shows the percentage and a bar.
- **Settings, Updates card:**
  - "Version 0.1.1"
  - a checkbox, "Check for updates automatically", with "ByteBough asks GitHub for the newest version when it starts and every 6 hours. Your file names and paths never leave this PC."
  - **Check for updates**, with the status: "Checking…", "ByteBough is up to date.", "Version 0.2.0 is available.", "Couldn't check for updates. Check your connection and try again." or "This is a development build, so it doesn't update itself."
- **Automatic checks that fail stay silent.** A manual check always shows its result.

- [ ] Write the failing Core tests, watch them fail, then make them pass:
  - `AppVersionTests`:
    - `Parses_tags_and_plain_versions` (`v0.2.0`, `0.2.0`, `1.10.3-ci.42`, `0.2.0+abc`)
    - `Rejects_bad_versions` (empty, `v1`, `1.2`, `1.2.x`, null)
    - `Orders_by_number_not_text` (0.10.0 > 0.9.0)
    - `A_prerelease_is_older_than_its_release`
    - `Only_0_0_0_dev_is_a_development_build`
  - `UpdateFinderTests`:
    - `Newest_newer_release_with_both_files_is_offered`
    - `Drafts_and_prereleases_are_never_offered`
    - `Release_missing_its_hash_file_is_passed_over`
    - `Same_or_older_version_is_up_to_date`
    - `Notes_list_every_newer_version_newest_first`
    - `Files_hosted_anywhere_else_are_refused`
    - `Garbled_reply_is_a_failed_check_not_a_crash`
    - `Development_build_is_never_offered_an_update`
  - `Sha256FileTests`:
    - `Reads_the_hash_from_sha256sum_output`
    - `Reads_a_bare_hash_in_either_case`
    - `Wrong_length_or_letters_give_no_hash`
  - `UpdateDownloaderTests`, using a fake `HttpMessageHandler` and a temp folder:
    - `Matching_download_returns_the_installer`
    - `Damaged_download_is_deleted_and_reported`
    - `Progress_counts_up_to_the_full_size`
    - `Cancel_leaves_no_partial_file`
    - `Dropped_connection_leaves_no_partial_file`
    - `Older_downloads_are_cleared_first`
  - `ReleaseNotesTextTests`: `GitHub_notes_become_plain_text` (headings, `*` bullets become `•`, bold removed, `[text](url)` becomes `text`)
  - `UpdateInstallTests`:
    - `Per_user_install_updates_for_the_current_user`
    - `Program_Files_install_updates_for_everyone`
    - `Without_the_uninstaller_it_cannot_update_itself`
    - `Arguments_are_silent_and_relaunch`
  - `UpdatePromptTests`:
    - `Automatic_check_opens_the_dialog_once_per_version`
    - `Manual_check_always_opens_it`
    - `A_version_newer_than_the_one_put_off_opens_it_again`
  - `SettingsFileTests`: `Old_settings_files_check_for_updates`
- [ ] Commit: `Find and download updates from GitHub Releases, checked against their SHA-256`
- [ ] Build the App side, the `.iss` change, the workflow change and `tools/fake-update-feed.cs`.
- [ ] **End-to-end on this PC, with your OK, as in Task 1:**
  - Build installers `0.1.90` and `0.1.91`. Install 0.1.90 for your user only.
  - Serve 0.1.91 from the fake feed and start ByteBough with `BYTEBOUGH_UPDATE_FEED` set.
  - Check the dialog and the card, then **Update now**: it downloads, closes, installs and reopens, and Settings says "Version 0.1.91".
  - Also check that a wrong `.sha256` shows the error and installs nothing, and that **Later** keeps the dialog shut on the next 6-hour check.
  - Uninstall afterwards. `%LOCALAPPDATA%\ByteBough` must still be there.
  - Take screenshots of the ByteBough window only.
- [ ] Commit: `Add the update dialog, sidebar card and Settings card, and attach a SHA-256 file to releases`
- [ ] Push `phase-2` and check CI is green.
- [ ] **Ask you:** "Merge into main and tag v0.1.1?" On yes: push `main` and the tag, and check the draft has both files. Once it's published, an installed v0.1.1 should say "ByteBough is up to date."
