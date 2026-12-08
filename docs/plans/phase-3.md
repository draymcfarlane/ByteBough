# Phase 3 Implementation Plan: fast scan, History, Settings, First run, light theme (ByteBough 1.0)

> **For agentic workers:** use superpowers:executing-plans to build this plan task by task. Tasks use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Finish everything the design asks of version 1:
- **Fast scan:** reads a drive's file index, so a full drive takes seconds.
- **History:** every clean-up, where each file went, and a CSV export.
- **Settings:** fast scan, folders never to scan, the default clean-up destination, skipping items too big for the Recycle Bin, marking folders as yours, and the theme.
- **First run:** a welcome screen shown the first time ByteBough opens.
- **Light theme:** ByteBough follows Windows' light or dark setting.

It also fixes the small issues left over from Phase 2. The end of this phase is **ByteBough 1.0.0**.

**Architecture:**
- **Core** decides everything that can be tested on Linux:
  - the drive index, and the file format the index travels in
  - choosing a folder reader before a scan starts
  - never-scan folders, folders you mark as yours, and other accounts' folders
  - History's rows and the CSV export
  - the new settings
  - the label colours and their contrast
- **Windows** reads a drive's file table with `FSCTL_QUERY_FILE_LAYOUT`. It also runs the small **index helper**, the only piece of ByteBough that ever runs as admin, and talks to it over a named pipe.
- **App** adds the First run and History pages and the rest of Settings, follows the Windows theme, and starts the helper.

**Tech stack:** Phase 2's stack. Nothing new to install.

**Spec:**
- `docs/design.md`: §2 Goals, §4 Scanning, Labeling, Clean-up, Screens, Settings (v1) and Privacy, §7 Phase 3, §9
- Designs: `docs/designs/png/0-first-run.png`, `1-home.png` (the fast scan checkbox), `7-history.png`, `8-settings.png`
- The safety rules in `CLAUDE.md`
- The deferred minors in `docs/plans/phase-1-rulings.md` and `phase-2-rulings.md`

---

## When you get 1.0

Phase 3 works on the `phase-3` branch, pushed to GitHub so CI checks every task. When the check-up (Task 12) is done, I'll ask whether to merge into `main` and push the tag `v1.0.0`. GitHub then builds `ByteBough-Setup.exe` and puts it in a **draft** release. You press **Publish** when you're ready. That's the first public release, as you decided.

**Some steps need you at the PC.** Reading a drive's file index needs admin rights, so Windows shows its "Do you want to allow this app to make changes?" prompt. I'm not allowed to click Yes on those prompts, so a few checks in Tasks 3, 4 and 12 wait for you to click it. I'll say when.

## Calls I made (tell me if you disagree)

**Fast scan**
1. **One admin prompt per ByteBough session, the first time you fast-scan.** The design says "Asks for admin each time ByteBough starts". I'd rather not run the whole app as admin. Instead, a small helper does only one thing as admin: it reads the drive's file index. It's ByteBough.exe started in a special mode.
   - The window, Explorer and clean-up never run as admin, so a clean-up can never remove something Windows protects.
   - The helper starts at your first fast scan (that's when the prompt appears) and closes with ByteBough.
   - The Settings wording becomes: "Reads the drive's file index directly. Windows asks for admin permission the first time you scan after starting ByteBough."
   - A simpler alternative is one prompt on every fast scan, with no helper left running. Say if you'd prefer that.
2. **Fast scan works on local NTFS drives,** which is nearly every Windows drive. That includes folder scans on those drives. USB sticks formatted FAT32 or exFAT, and network folders, use the standard scan, with a note saying why.
3. **If you say No to the admin prompt,** that scan runs as a standard scan, with the note "Fast scan needs admin permission, so this is a standard scan." ByteBough doesn't ask again until you restart it.
4. **Fast scan can see folders the standard scan can't open,** such as other accounts' folders in `C:\Users`. These get a new label, **"Another account's files"** ("Belongs to another account on this PC, so ByteBough leaves it alone."), and can't be ticked. The standard scan uses the same label for them.
5. **How the index is read:** `FSCTL_QUERY_FILE_LAYOUT`, Windows' documented way to list a drive's whole file table, rather than parsing the raw MFT bytes myself.
   - Task 3's first step checks it on this PC: names, folders, sizes and dates must all be there, and a full scan of C: must be at least 3× faster than the standard scan.
   - If it fails that check, I switch to reading the raw MFT. Only the Windows reader changes; the rest of fast scan stays the same.
6. **"Space ByteBough couldn't read" stays.** With fast scan it shrinks to NTFS's own bookkeeping files.

**Settings**
7. **Default destination:** the review dialog starts with whatever Settings says. If the default folder is missing (say, an unplugged drive), the dialog starts with the Recycle Bin and says so.
8. **"Skip files too big for the Recycle Bin instead of asking"** is on by default, as in the design.
   - When on: those items are left out from the start, named in one note, and not counted in Step 1's title.
   - When off: you get today's per-item warning with **Skip it**.
   - Either way, they're never deleted. The setting only matters when the destination is the Recycle Bin.
9. **Never scan these folders:**
   - A folder on the list shows in Explorer as **Not scanned**, with no size.
   - It, and the folders above it, can't be ticked as a whole, because ByteBough doesn't know what's inside.
   - Scanning that folder directly still works, since you asked for it.
   - Changes take effect on your next scan.
10. **Mark a folder as mine:**
    - Everything inside is labeled Your files ("You marked this folder as yours."), so it's never offered as a cache or app files.
    - System items and Windows' own folders (Documents, AppData…) keep their labels.
    - The design only has the button. Settings also lists the folders you marked, each with **Remove**, so you can undo it.
    - Takes effect on your next scan.
11. **Rule downloads wait for Phase 4.** The Labels card's "Download new folder rules automatically", "Check for new rules" and "Last updated" need the rules service, so they're hidden in 1.0.
12. **Theme:** System (the default; follows Windows), Dark or Light. It switches straight away, without a restart, and the caption buttons and Mica follow.
13. **Settings order:**
    - Scanning
    - Scan results (from Phase 1; it isn't in the design but stays)
    - Clean-up
    - Labels
    - Updates
    - Appearance, which shows the version as in the design

**History**
14. **Each clean-up is one row, newest first.** Its title comes from what went:
    - one item: its own title ("Steam shader cache")
    - items of one kind: "214 old downloads"
    - a mix: "5 items from C: (caches, old versions)"

    Clean-ups from before Phase 3 didn't log kinds, so they read "3 items from C:".
15. **Size** is what actually went. **Freed in total** counts the Recycle Bin, and moves to *another* drive. A move within the same drive frees nothing.
16. **Details** opens the row's items. An item that didn't go shows why ("Skipped: in use").
    - **Open Recycle Bin** or **Open folder** opens where the items went.
    - **Export log (.csv)** saves the whole log to a file you pick.
    - The CSV is made safe for Excel: a cell starting with `=`, `+`, `-` or `@` gets a `'` in front, so Excel can't run it as a formula.
    - If you pick a folder that syncs to the cloud, ByteBough warns you first, because file names would leave this PC.
17. **"View in History"** on the Result page opens History with that clean-up expanded. History only lists; restoring is done in the Recycle Bin or the folder.

**First run**
18. **Shown once:** whenever settings.json says it hasn't been shown yet, so you'll see it once after updating too.
    - No sidebar while it shows.
    - **Use fast scan** only turns the setting on; the admin prompt comes with the first scan.
    - Closing the window before choosing shows it again next time.
    - The update check waits until First run is done.

**Leftovers and release**
19. **The Phase 1 and 2 deferred minors are fixed in Tasks 10 and 11.** One is left out: "every original was kept" can be wrong with mount points. That needs mount points to happen at all, so it stays deferred.
20. **The end of Phase 3 is ByteBough 1.0.0.** Phase 4 (the rules service, watching for new clutter) comes after 1.0.

**Safety while building (rule 7)**
21. **Nothing in this phase cleans real files.**
    - Fast scan, History and the CSV export only read.
    - Real-app checks of clean-up still use the playground. The Debug-build lock stays.
    - The admin-only tests read the drive index of C: (names and sizes, in memory only) and nothing else.

## Global constraints

- Everything in Phase 1 and 2's global constraints still applies:
  - the SDK pin
  - Core has no Windows APIs
  - paths are compared case-insensitively
  - numbers use the invariant culture
  - binary units
  - package versions are central
  - wording and layout match the designs, with accent `#5BD68A`
  - only `RecycleBinExecutor` and `MoveExecutor` touch user files
  - every clean-up outcome is logged
  - tests that clean or move work only under `%TEMP%\ByteBough.Tests`
- **Admin rights:**
  - Only the index helper ever runs as admin.
  - It opens the volume read-only and writes only to its pipe.
  - It accepts nothing but a drive root like `C:\`.
  - It exits when ByteBough or its pipe closes.
  - The main app never asks for admin for itself.
  - Clean-up never runs in the helper.
- **Folders whose contents ByteBough doesn't know can never be ticked as a whole:** never-scan folders, other accounts' folders and unreadable folders.
- **No telemetry, as before.** The only network use is still the update check and the installer download. The helper's pipe is local to this PC and only your account can open it.
- **No fixed colours outside `Styles/Theme.xaml`** once Task 8 is done. Every colour has a Dark and a Light value.
- Commits are authored by you, with no `Co-Authored-By` lines.
- **Before every commit:**
  - `dotnet build` with 0 warnings
  - `dotnet test` passes
  - when Core changed, the Docker tests pass too
- The `phase-3` branch is pushed, and must be green on GitHub before a task is marked done.
- After any App change, `bin\Debug` is rebuilt, so your desktop shortcut opens the newest version.

## Review focus

These are inputs the design implies but doesn't spell out. Each one has a test in the task named in brackets.

1. **Fast and standard scans disagree** on hard links, junctions, OneDrive online-only files, NTFS's own files or other accounts' folders. The same folder must give the same tree, file counts and sizes either way. [Tasks 2, 3]
2. **The admin helper is misused or misbehaves:**
   - another program connects to its pipe
   - it's asked for anything but a drive root
   - it outlives ByteBough
   - it dies halfway through an index

   Each case ends in a refused connection or a standard scan with a note, never a hang or a wrong tree. [Task 4]
3. **Folders with unknown contents get ticked as a whole and recycled unseen:** never-scan folders, other accounts' folders, and the folders above them. [Tasks 2, 5]
4. **A clean-up log that's damaged, huge, or holds names that break a CSV or run as Excel formulas.** History still shows every good line, quickly, and the CSV is quoted and formula-safe. [Task 7]
5. **Settings from Phase 2 and things that changed since:**
   - a settings.json without the new fields, or with odd values, keeps everything else and gets defaults
   - a default folder that's gone (an unplugged drive) falls back to the Recycle Bin with a note

   [Task 1]
6. **Light-theme leftovers:** a fixed dark colour, or a label chip that can't be read on its background. [Task 8]

---

### Task 1: New settings, and the Clean-up card

**Files:**
- Core: `Settings/AppSettings.cs`, `Settings/SettingsFile.cs`, new `Settings/ThemeChoice.cs`, `Cleanup/CleanupPlanner.cs`, `Cleanup/CleanupWording.cs`
- Tests: `Settings/SettingsFileTests.cs`, `Cleanup/CleanupPlannerTests.cs`, `Cleanup/CleanupWordingTests.cs`
- App:
  - `ViewModels/SettingsViewModel.cs`, `Views/SettingsPage.xaml` (cards in call 13's order; this task adds Clean-up)
  - `ViewModels/CleanupReviewViewModel.cs`, `Views/CleanupReviewDialog.xaml`

**Produces:**
```csharp
public enum ThemeChoice { System, Dark, Light }
// AppSettings keeps its three positional values; the new ones are init properties with these defaults:
bool FastScan = false; IReadOnlyList<string> NeverScan = []; IReadOnlyList<string> MineFolders = [];
CleanupDestination DefaultDestination = RecycleBin; string? DefaultFolder = null;
bool SkipTooBigForRecycleBin = true; ThemeChoice Theme = System; bool FirstRunDone = false;
// CleanupPlanner
static IReadOnlyList<Precheck> LeftOutUpFront(IReadOnlyList<Precheck> prechecks, CleanupDestination destination, bool skipTooBig);
// CleanupWording
static string TooBigNote(int count, long size);
static string DefaultFolderMissing(string folder);
```

**Rules:**
- **Loading settings:**
  - A missing field keeps its default.
  - A null list becomes empty.
  - Folder lists drop blanks and repeats: same path ignoring case and a trailing `\`, keeping the first.
  - A blank `DefaultFolder` is null, and `Folder` without one becomes `RecycleBin`.
  - Enums are saved as text. An unknown value (say `"theme": "purple"`) gives that setting's default and keeps the rest.
- **`LeftOutUpFront`** returns the `TooBigForRecycleBin` prechecks, but only when the destination is the Recycle Bin and `skipTooBig` is on.
  - Those items get no per-item warning and aren't counted in Step 1's title or totals. Step 1 now counts only what will go, which fixes a Phase 2 minor.
  - They're named in one note instead.
- **Wording:**
  - `TooBigNote`:
    - "1 item (18 GB) is too big for the Recycle Bin, so it's left out. You can change this in Settings."
    - "3 items (40 GB) are too big for the Recycle Bin, so they're left out. You can change this in Settings."
  - `DefaultFolderMissing`: "Your default folder E:\Archive isn't available, so the Recycle Bin is picked."
- **The review dialog starts** with `DefaultDestination` and `DefaultFolder`. A default folder that doesn't exist falls back as in call 7.
- **The Clean-up card** has these controls, worded exactly as in `8-settings.png`:
  - Default destination: Recycle Bin, or A folder with its path and **Change…** (the same folder checks as the review dialog)
  - the skip-too-big checkbox
  - the lock line "ByteBough always asks you to confirm twice. This can't be turned off."

- [ ] Write the failing tests:
  - `Settings_from_before_phase_3_get_the_new_defaults`: `{"saveFullResults":false}` gives every default above, and `SaveFullResults` false
  - `New_settings_round_trip`
  - `Folder_lists_drop_blanks_and_repeats`: `["E:\\Raw", "", "e:\\raw\\", "C:\\x"]` becomes `["E:\\Raw", "C:\\x"]`
  - `A_folder_destination_without_a_folder_is_the_Recycle_Bin`
  - `An_unknown_theme_keeps_the_other_settings`
  - `Too_big_items_are_left_out_up_front_when_the_setting_is_on`
  - `Too_big_items_keep_their_warning_when_the_setting_is_off`
  - `Moving_to_a_folder_leaves_nothing_out_for_size`
  - `Step_1_title_counts_only_what_will_go`: 3 ticked, 1 left out, gives "Clean up 2 items (…)"
  - `Too_big_note_wording` (one, and several)
  - `Default_folder_missing_wording`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Check in the app, on the playground:
  - set A folder in Settings, open the review dialog, and confirm it starts on that folder
  - point the default at a missing folder, and confirm the Recycle Bin is picked with the note
- [ ] Commit: `Add Phase 3 settings and the Clean-up card: default destination and skipping items too big for the Recycle Bin`

### Task 2: The drive index and choosing a reader (Core)

**Files:**
- Core:
  - new `Scanning/IndexRecord.cs`, `Scanning/DriveIndex.cs`, `Scanning/DriveIndexStream.cs`, `Scanning/ScanMethod.cs`
  - `Scanning/DirectoryWalker.cs`, `Scanning/ScanSession.cs`, `Scanning/ScanProgress.cs`
  - `Labels/LabelKind.cs`, `Labels/LabelEngine.cs`
- Tests: `Scanning/DriveIndexTests.cs`, `Scanning/DriveIndexStreamTests.cs`, `Scanning/DirectoryWalkerTests.cs`, `Labels/LabelEngineTests.cs`, `Explorer/SelectionTests.cs`

**Produces:**
```csharp
// One name of one file or folder. A hard-linked file has one record per name, all with the same FileId.
public readonly record struct IndexRecord(ulong FileId, ulong ParentId, string Name, bool IsFolder, long LogicalSize,
    long AllocatedSize, FileAttributes Attributes, uint ReparseTag, DateTime LastWriteUtc, DateTime LastAccessUtc);

public sealed class DriveIndex : IDirectoryReader      // thread-safe after construction
{
    public DriveIndex(string volumeRoot, ulong rootId, IEnumerable<IndexRecord> records);
    public int Count { get; }
    public DirectoryListing Read(string folderPath);  // a path not in the index: CouldNotRead
}

public enum DriveIndexStatus { Ok, NotSupported, AccessDenied, Failed }
public sealed class DriveIndexWriter(Stream stream)
{
    public void WriteHeader(DriveIndexStatus status, ulong rootId, string? message);
    public void Write(in IndexRecord record);
    public void Finish();
}
public sealed record DriveIndexReadResult(DriveIndexStatus Status, DriveIndex? Index, string? Message);
public static class DriveIndexStream
{
    public static DriveIndexReadResult Read(Stream stream, string volumeRoot, CancellationToken ct);
}

public enum ScanMethod { Standard, Fast }
public sealed record ReaderChoice(IDirectoryReader Reader, ScanMethod Method, string? Note);
// DirectoryWalker: the existing Start(request, ct) becomes this with the walker's own reader, Standard, no note.
public static ScanSession Start(ScanRequest request, ILabeler labeler,
    Func<CancellationToken, Task<ReaderChoice>> chooseReader, CancellationToken ct);
// ScanSession gains: ScanMethod Method, string? MethodNote, bool IsPreparing (true until the reader is chosen)
```

**Rules:**
- **`DriveIndex.Read`:**
  - lists the folder's children in name order, ignoring case
  - matches paths ignoring case and a trailing `\`
  - accepts folders below the volume root, for folder scans
  - copies each record's fields into a `DirectoryEntry`, with `FileId` as is, so the walker's hard-link check works unchanged
- **The stream format:**
  - A header holds a magic `BBIX`, format version 1, the status, the root ID and an optional message.
  - Then come length-prefixed records and an end marker.
  - `Read` never throws for bad input; it returns `Failed` with a message. That covers a wrong magic, a newer version, a stream cut short, a name longer than 32,767 characters, or more than 100 million records.
  - Cancelling throws `OperationCanceledException`.
- **The walker:**
  - Runs `chooseReader` inside the scan's task, with `IsPreparing` true until it returns, then walks with the chosen reader.
  - Cancelling while choosing ends the scan as Cancelled. A chooser that throws ends it as Failed.
- **Other accounts:** a folder directly inside the Users folder, other than your profile, `Public`, `Default`, `Default User` and `All Users`, gets `LabelKind.OtherAccount`.
  - The label reads "Another account's files", with the why "Belongs to another account on this PC, so ByteBough leaves it alone."
  - It isn't selectable, and everything inside inherits it.

- [ ] Write the failing tests:
  - `Lists_a_folders_children_from_the_index`
  - `Paths_are_matched_without_case`
  - `A_path_not_in_the_index_could_not_be_read`
  - `A_hard_linked_file_is_listed_in_each_folder_with_one_file_id`, then walked: its size counts once
  - `A_folder_scan_starts_below_the_drive_root`
  - `Reading_from_many_threads_gives_the_same_listings`
  - `Records_round_trip` (including non-English names and file times of 0)
  - `A_failure_status_carries_its_message`
  - `A_stream_cut_short_is_failed_not_a_crash`
  - `Garbage_is_failed_not_a_crash`
  - `A_huge_name_is_failed_without_allocating_it`
  - `Cancelling_stops_reading`
  - `The_reader_is_chosen_before_the_walk_starts`: Method Fast, the note kept, the tree as the fake drive
  - `While_the_reader_is_being_chosen_the_session_says_so`
  - `Cancelling_while_choosing_cancels_the_scan`
  - `A_chooser_that_throws_fails_the_scan`
  - `Another_accounts_folder_cannot_be_selected`
  - `Your_profile_and_Public_are_not_another_account`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Commit: `Add the drive index, its stream format, and choosing a reader before a scan`

### Task 3: Reading a drive's file index (Windows)

**Files:**
- Windows:
  - new `Scanning/VolumeLayoutReader.cs`
  - the `FSCTL_QUERY_FILE_LAYOUT` structs and `OpenFileById` in `Interop/NativeMethods.cs`
  - new `Scanning/Elevation.cs` (`IsElevated`)
- Tests: `Scanning/VolumeLayoutReaderTests.cs`

**Produces:**
```csharp
public static class VolumeLayoutReader
{
    // Writes the header, every record and the end marker. Needs admin; without it, the header says AccessDenied.
    public static DriveIndexStatus WriteTo(string volumeRoot, DriveIndexWriter writer, CancellationToken ct);
    public static bool CanRead(string fileSystemName, DriveType driveType);   // NTFS on a fixed or removable drive
}
```

**Rules:**
- **What gets left out or chosen:**
  - NTFS's own files are skipped: file number (low 48 bits) below 16, except the root (5), plus everything inside `$Extend`.
  - DOS 8.3 short names are skipped. A hard-linked file gives one record per long name.
  - Sizes come from the unnamed `$DATA` stream only, as the standard scan does: `EndOfFile` is LogicalSize, `AllocationSize` is AllocatedSize. Folders are 0.
- **Reparse points:** an entry with the reparse-point attribute gets its tag from `OpenFileById` plus `FileAttributeTagInfo`. If that fails, it gets a tag the walker treats like a junction (not followed).
- **Status:**
  - A volume that `CanRead` rejects is `NotSupported`.
  - Opening `\\.\C:` without admin is `AccessDenied`.
  - Anything else that goes wrong is `Failed`, with the Windows error text.
- **CI:** GitHub's Windows runner is admin, so the "admin only" tests run there too, reading the runner's own C:.

- [ ] **Check the approach first, with throwaway code** (you click Yes on the admin prompt). Read C:'s layout and confirm:
  - every record has its name, parent, unnamed-stream sizes, and last-write and last-access times (compare 50 random files with `Win32DirectoryReader`)
  - the full read plus the walk is at least 3× faster than the standard scan of C:

  Record the numbers as a ruling. If either check fails, call 5's fallback applies: read the raw MFT instead, with the same `WriteTo` signature.
- [ ] Write the failing tests. Those marked "admin only" call `Assert.SkipUnless(Elevation.IsElevated, "Run elevated to test reading the drive index.")`:
  - `Can_read_NTFS_but_not_FAT_or_network`
  - `Without_admin_the_index_is_access_denied`: runs only when NOT elevated, so it runs in normal `dotnet test`
  - `Reads_the_system_drive_index` (admin only)
  - `Index_matches_the_standard_scan_for_a_temp_tree` (admin only). The tree under `%TEMP%\ByteBough.Tests` holds:
    - files of known sizes
    - an empty file
    - a hard link
    - a junction
    - a compressed file

    Walking it through `DriveIndex` and through `Win32DirectoryReader` must give the same names, counts and logical sizes, and allocated sizes within 1%.
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS: normally, and once elevated (`Start-Process -Verb RunAs dotnet test …`, where you click Yes).
- [ ] Commit: `Read a drive's file index with FSCTL_QUERY_FILE_LAYOUT`

### Task 4: Fast scan in the app: the admin helper

**Files:**
- Windows:
  - new `Scanning/IndexHelperClient.cs`: starts the helper, owns the pipe, asks for indexes
  - new `Scanning/IndexHelperHost.cs`: the helper's side
  - new `Scanning/FastScanner.cs`
- Core: new `Scanning/FastScanWording.cs`
- App:
  - new `Program.cs`: our own `Main`, with `DISABLE_XAML_GENERATED_MAIN` in the csproj
  - `Services/ScanService.cs`
  - `ViewModels/HomeViewModel.cs`, `Views/HomePage.xaml`: the checkbox works, two-way with the setting
  - `ViewModels/ScanningViewModel.cs`, `Views/ScanningPage.xaml`
  - `ViewModels/ExplorerViewModel.cs`: the note in the info bar
  - Settings: the Scanning card's Fast scan checkbox
- Tests: Windows `Scanning/IndexHelperTests.cs`, Core `Scanning/FastScanWordingTests.cs`

**Produces:**
```csharp
public enum HelperStart { Started, Declined, Failed }
public interface IHelperLauncher { HelperStart Start(string arguments, out int processId); }   // real one: ShellExecuteEx "runas"
public sealed class IndexHelperClient(IHelperLauncher launcher) : IDisposable
{
    public Task<DriveIndexReadResult> ReadIndexAsync(string volumeRoot, CancellationToken ct);
    public bool Declined { get; }   // set when you said No; not asked again this run
}
public static class IndexHelperHost { public static int Run(string pipeName, int parentProcessId); }   // the helper's exit code
public sealed class FastScanner(IndexHelperClient helper, Func<string, bool> canFastScan) : IFileSystemScanner;
public static class FastScanWording
{
    public const string Preparing = "Reading {0}'s file index…";   // "Reading C:'s file index…"
    public const string Declined = "Fast scan needs admin permission, so this is a standard scan.";
    public const string NotSupported = "This drive can't be fast-scanned (it isn't NTFS), so this is a standard scan.";
    public const string NetworkFolder = "Network folders use the standard scan.";
    public const string Failed = "Fast scan didn't work this time, so this is a standard scan.";
}
```

**Rules:**
- **`Main`:**
  - `ByteBough.exe --index-helper <pipe> <parentPid>` runs `IndexHelperHost.Run` and exits without starting WinUI.
  - Anything else starts the app as now.
- **The client:**
  - Creates the pipe `ByteBough-index-<new GUID>`, with an ACL that lets only your account in (`NamedPipeServerStreamAcl.Create`) and one instance.
  - Starts the helper with `runas`. Windows' "cancelled" error (1223) means Declined.
  - Waits up to 30 seconds for the connection, then checks `GetNamedPipeClientProcessId` equals the helper's process ID. Anyone else is disconnected, and the result is Failed.
  - Requests are one line, `INDEX C:\`. The reply is a `DriveIndexStream`.
  - If the helper has died, the next fast scan starts a new one, which means a new prompt.
- **The host:**
  - Connects, then serves requests until the pipe closes or the parent process exits.
  - Answers anything but `^[A-Za-z]:\\$` with a `Failed` header.
  - Writes nothing anywhere except the pipe.
- **`FastScanner`** uses `DirectoryWalker.Start` with a chooser:
  - A network path, or a volume `canFastScan` rejects, gets the standard reader with the matching note.
  - An `Ok` index gives `DriveIndex` with Method Fast.
  - Anything else gives the standard reader, Method Standard, with the matching note.
- **`ScanService`** uses `FastScanner` when the FastScan setting is on, and `StandardScanner` when it's off.
- **The Scanning page** shows `Preparing` while `IsPreparing` is true, then the usual progress. Its note, and Explorer's info bar, show `MethodNote` when there is one.

- [ ] Write the failing tests. They use a fake launcher that runs the host on a thread in the test process, so no admin is needed:
  - `An_index_arrives_through_the_pipe`
  - `A_connection_from_another_process_is_refused`: the launcher reports a different process ID
  - `The_helper_refuses_anything_but_a_drive_root`: `INDEX C:\Windows`, `INDEX \\server\share`, `INDEX ..\x`
  - `The_helper_stops_when_its_parent_is_gone`
  - `When_the_helper_dies_mid_index_the_scan_falls_back_with_a_note`
  - `Saying_no_falls_back_and_is_not_asked_again_this_run`
  - `A_network_folder_uses_the_standard_scan_with_a_note`
  - `Fast_scan_wording`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker for Core.
- [ ] Check in the app (you click Yes on the prompt):
  - turn on Fast scan, scan C:, and record the time
  - scan C: again with it off, and record the time
  - compare totals, file counts and the Explorer tree for `C:\Users\you\ByteBough-Playground`
  - compare the totals and counts (numbers only) for your OneDrive folder, which holds online-only files
  - scan a USB or exFAT drive if one is plugged in
  - say No once, to see the fallback note
- [ ] Commit: `Add fast scan: an admin-only helper reads the drive index, and the app falls back to the standard scan`

### Task 5: Never scan these folders

**Files:**
- Core:
  - `Scanning/ScanRequest.cs` (`IReadOnlyList<string> NeverScan`)
  - `Scanning/DirectoryWalker.cs`
  - `Scanning/ScanNode.cs` (`NotScanned`, `HoldsNotScanned`)
  - `Explorer/Selection.cs`
  - `Labels/LabelKind.cs` (`NotScanned`)
  - `Scans/ScanResultFile.cs` (format version 3)
- Tests: `Scanning/DirectoryWalkerTests.cs`, `Explorer/SelectionTests.cs`, `Scans/ScanResultFileTests.cs`
- App:
  - Settings: the Scanning card's list, with **Add folder…** and **Remove**
  - `Services/ScanService.cs`: passes the list
  - `ViewModels/TreeRowViewModel.cs`: the size shows "—", plus the tooltip

**Rules:**
- **Which folders are skipped:** a folder whose path matches a NeverScan entry (ignoring case and a trailing `\`), below the scan's root. The root itself is always read.
- **The skipped folder:**
  - is added to the tree but never read, and its children are never listed
  - has `NotScanned` set and size 0
  - is labeled "Not scanned", with the why "You chose never to scan this folder. You can change this in Settings → Scanning."
- **The folders above it** get `HoldsNotScanned`, with the tooltip "Holds a folder you chose never to scan, so it can't be selected as a whole. Open it to pick items inside."
- **`Selection.CanSelect`** is false for both `NotScanned` and `HoldsNotScanned`.
- **"Space ByteBough couldn't read":** when a drive scan skipped anything, its why ends with " It also includes folders you chose never to scan."
- **Saved results v3** keep `NotScanned`; `HoldsNotScanned` is worked out again on load. Version 2 files still open.
- **The Settings list:**
  - Empty, it shows "None. Scans include every folder."
  - Under the list: "Takes effect next time you scan."

- [ ] Write the failing tests:
  - `A_folder_you_never_scan_is_listed_but_not_read`: the fake drive counts reads, and that folder's count is 0
  - `A_never_scan_folder_and_the_folders_above_it_cannot_be_selected`
  - `Scanning_a_never_scan_folder_itself_reads_it`
  - `Never_scan_paths_match_without_case_or_trailing_slash`
  - `The_unread_space_row_mentions_skipped_folders`
  - `Saved_results_keep_folders_that_were_not_scanned`
  - `Version_2_results_still_open`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Check in the app: add a playground subfolder to the list, scan the playground, see Not scanned, and try to tick it and its parent.
- [ ] Commit: `Let Settings list folders never to scan, shown as Not scanned and never selectable as a whole`

### Task 6: Mark a folder as mine

**Files:**
- Core: `Labels/LabelEngine.cs` (the constructor takes `IReadOnlyList<string> mineFolders`), and wherever a `LabelEngine` is built
- Tests: `Labels/LabelEngineTests.cs`
- App: Settings, the Labels card

**Rules:**
- **When it applies:** after steps 1–2 (System) and before step 3 (rules).
- **What it covers:** a marked folder and everything inside it, matched ignoring case and a trailing `\`.
- **What it does:** the label becomes Your files, with the why "You marked this folder as yours."
- **What it doesn't override:**
  - System items keep their label.
  - A folder that would be `Protected` (Windows' own folders) keeps its label and protection.
  - Their contents still become Your files.
- **The Labels card:**
  - Explanation: "Folders you mark are labeled Your files, so ByteBough never suggests clearing them as caches or app files. Takes effect next time you scan."
  - The list of marked folders, each with **Remove**, then **Mark a folder as mine…**
  - Rule downloads are hidden (call 11).

- [ ] Write the failing tests:
  - `A_folder_you_marked_is_your_files`
  - `Everything_inside_a_marked_folder_is_your_files`
  - `Marking_does_not_override_System`
  - `Windows_own_folders_inside_a_marked_folder_keep_their_label`: marking `C:\Users\you` leaves AppData as AppData, still protected
  - `Marked_folders_match_without_case`
  - `A_marked_cache_is_not_offered_on_Suggestions`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Commit: `Let Settings mark folders as yours, so they're labeled Your files`

### Task 7: History and the CSV export

**Files:**
- Core:
  - `Cleanup/CleanupLog.cs`: `CleanupLogEntry` gains optional `Title`, `Kind` and `Folder`
  - new `Cleanup/CleanupHistory.cs`, `Cleanup/HistoryWording.cs`, `Cleanup/CleanupLogCsv.cs`
- Windows: `RecycleBinExecutor`, `MoveExecutor` pass each item's title, its node's label kind and the destination folder to the log
- Tests: `Cleanup/CleanupHistoryTests.cs`, `Cleanup/CleanupLogCsvTests.cs`, `Cleanup/CleanupLogTests.cs`
- App:
  - new `Views/HistoryPage.xaml`, `ViewModels/HistoryViewModel.cs` (with a row view model)
  - `Services/NavigationService.cs`: `Navigate(string pageKey, object? parameter)`, and History now goes to `HistoryPage`
  - `ViewModels/CleanupResultViewModel.cs`, `Views/CleanupResultPage.xaml`: **View in History**

**Produces:**
```csharp
public sealed record HistoryItem(string Path, long Size, bool Went, string ResultText);
public sealed record HistoryBatch(string Id, DateTime WhenUtc, string Title, string WentTo, bool ToRecycleBin,
    string? Folder, long Size, long Freed, IReadOnlyList<HistoryItem> Items);
public sealed record CleanupHistory(IReadOnlyList<HistoryBatch> Batches, long FreedTotal)
{
    public static CleanupHistory From(IReadOnlyList<CleanupLogEntry> entries);
}
public static class HistoryWording
{
    public static string When(DateTime whenLocal, DateTime nowLocal);  // "Today, 1:18 AM", "Yesterday, 9:05 PM", "Nov 28", "Nov 28, 2025"
    public const string Empty = "No clean-ups yet. When you clean something up, it's listed here with where it went.";
}
public static class CleanupLogCsv { public static void Write(IEnumerable<CleanupLogEntry> entries, TextWriter writer); }
```

**Rules:**
- **Rows:**
  - A row is all entries with one `Batch`, dated by its earliest entry, newest first.
  - An entry "went" when its result is `Recycled` or `Moved`.
  - Size is the sum of what went. Freed follows call 15: a move counts when its new path is on a different drive.
- **Titles (call 14)**, counting items by distinct `Title`, or by path for old lines:
  - one item: its title, or the file name for old lines
  - all the same kind: "{n} {kind}"
  - otherwise: "{n} items from {drive}", plus " ({kinds})" with up to 3 kinds, largest first
- **Kind words:**

  | Kind | Word |
  |---|---|
  | Cache | caches |
  | Temp | temp files |
  | LikelyVersion | old versions |
  | OldDownload | old downloads |
  | Duplicate | duplicates |
  | AppOwned, AppData | app files |

  YourFiles and Unknown only appear in the mixed form, as "your files" and "other files".
- **Went to:**
  - "Recycle Bin", or the folder from `Folder`
  - for old lines, the parent of the first new path
  - if nothing moved: "{folder} (nothing moved)"
- **Items** that didn't go show their result text from `CleanupWording`, such as "Skipped: in use".
- **CSV:**
  - UTF-8 with a BOM, so Excel opens it correctly.
  - Columns: When (local, `yyyy-MM-dd HH:mm:ss`), Clean-up, Action, What, Path, Went to, Size (bytes), Result, Detail.
  - Quoting follows RFC 4180, so commas, quotes and line breaks are safe.
  - A cell starting with `=`, `+`, `-` or `@` gets a leading `'`.
- **The page** follows `7-history.png`:
  - the "Freed in total" and "Clean-ups" cards
  - the WHEN / WHAT / WENT TO / SIZE table, with **Details** and **Hide**
  - an expanded row showing its paths (monospace) and sizes, **Open Recycle Bin** or **Open folder**, and **Export log (.csv)**
  - Export uses the save picker, suggesting `bytebough-cleanup-log.csv`. A cloud-synced folder gets the warning dialog from call 16 first.
- **The Result page's View in History** opens History with that batch expanded and scrolled into view.

- [ ] Write the failing tests:
  - `Each_clean_up_is_one_row_newest_first`
  - `A_single_item_row_is_titled_by_the_item`
  - `A_row_of_one_kind_counts_its_items`: "214 old downloads"
  - `A_mixed_row_names_the_drive_and_kinds`: "5 items from C: (caches, old versions)"
  - `Rows_from_before_titles_were_logged_still_read`: "3 items from C:"
  - `Only_what_went_counts_toward_the_size`
  - `Freed_counts_the_Recycle_Bin_and_moves_to_another_drive_only`
  - `A_move_row_shows_its_folder`
  - `When_wording` (today, yesterday, this year, last year)
  - `An_empty_log_has_no_rows`
  - `A_damaged_line_does_not_hide_the_others`
  - `Ten_thousand_lines_load_in_under_a_second`
  - `Title_kind_and_folder_are_logged`
  - `Old_lines_without_a_title_still_read`
  - `Csv_has_a_header_and_one_line_per_entry`
  - `Commas_quotes_and_line_breaks_are_quoted`
  - `Cells_that_look_like_formulas_are_made_safe`
  - `Csv_times_are_local_and_sizes_are_bytes`
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Check in the app:
  - clean two playground items (one to the Recycle Bin, one moved)
  - open History and check the rows, Details and the Open buttons
  - export the CSV and open it in Excel or Notepad
  - check View in History from the Result page
- [ ] Commit: `Add History: every clean-up, where it went, and a CSV export of the log`

### Task 8: Light theme and the Appearance card

**Files:**
- Core: new `Labels/LabelPalette.cs`, new `Formatting/ColorContrast.cs`
- Tests: `Labels/LabelPaletteTests.cs`, `Formatting/ColorContrastTests.cs`
- App:
  - `App.xaml` (remove `RequestedTheme`), `Styles/Theme.xaml`
  - new `Services/ThemeService.cs`
  - `MainWindow.xaml.cs`: caption colours per theme
  - `Controls/LabelChip.xaml.cs`, `Views/CleanupLook.cs`, `ViewModels/PieViewModel.cs`
  - the four views with fixed colours: `ScanningPage`, `SuggestionsPage`, `CleanupResultPage`, `CleanupReviewDialog`
  - Settings, the Appearance card

**Produces:**
```csharp
public readonly record struct ChipColors(uint Back, uint Fore);   // 0xRRGGBB
public static class LabelPalette { public static ChipColors For(LabelKind kind, bool dark); }
public static class ColorContrast { public static double Ratio(uint rgbA, uint rgbB); }   // WCAG 2 contrast ratio
```

**Rules:**
- **Applying a theme:**
  - `ThemeService` sets the window content's `RequestedTheme` from the setting: System, Dark or Light.
  - It follows `ActualThemeChanged`, which fires when Windows switches.
  - It recolours the caption buttons: in light, dark glyphs with a faint black wash on hover.
- **Fixed colours:** every one in XAML moves into `Theme.xaml` with a Dark and a Light value. The task ends with a search showing no `Color="#` outside `Theme.xaml`.
- **Chips and pie:** label chips and pie slices pick their colours by the actual theme, and redraw when it changes.
- **The Appearance card** follows the design: a three-way System / Dark / Light switch, and "ByteBough {version}".

- [ ] Write the failing tests:
  - `Contrast_ratio_matches_known_values`: black on white is 21, a colour on itself is 1
  - `Every_label_kind_has_colours_in_both_themes`
  - `Every_label_chip_is_readable_in_both_themes`: the ratio is at least 4.5 for every kind and theme
- [ ] Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Check in the app, in Light and Dark, with only the ByteBough window captured:
  - every screen: Home, Scanning, Explorer, Suggestions, both review steps, Result, History, Settings
  - switching the theme while Explorer is open
- [ ] Commit: `Follow the Windows theme, with a light theme for every screen and a theme switch in Settings`

### Task 9: First run

**Files:** App:
- new `Views/FirstRunPage.xaml`, `ViewModels/FirstRunViewModel.cs`
- `Services/NavigationService.cs` (`PageKeys.FirstRun`)
- `MainWindow.xaml.cs`: the pane is hidden on First run, and the start page and update check wait for it

**Rules:**
- **When it shows:** at start-up, when `FirstRunDone` is false; otherwise Home.
- **The page** copies `0-first-run.png` exactly: the sprout, "Welcome to ByteBough", the three numbered cards, and the green "Turn on fast scan?" card.
- **The buttons:**
  - **Use fast scan** sets `FastScan` true and `FirstRunDone` true, then goes Home.
  - **Standard scan for now** sets `FastScan` false and `FirstRunDone` true, then goes Home.
- **The update check** starts only once First run is done.

- [ ] Check in the app:
  - with a backup of `settings.json`, set `firstRunDone` to false
  - start ByteBough and compare the page with the design in both themes
  - try each button, then close mid-way and restart
  - restore the backup
- [ ] Commit: `Add the First run welcome page with the fast scan choice`

### Task 10: Clean-up leftovers from Phase 2

**Files:**
- Windows: `Cleanup/MoveExecutor.cs`, `Cleanup/RecycleBinExecutor.cs`, `Cleanup/MovePrechecks.cs`
- Core: `Cleanup/CleanupPlanner.cs`, `Cleanup/CleanupWording.cs`, `Cleanup/TreeUpdate.cs`, `Cleanup/ItemOutcome.cs` (new `SkippedKeptCopyChanged`)
- App: `Services/CleanupService.cs`, `MainWindow.xaml.cs` (closing during a clean-up)
- Tests: the matching test files

**Fixes**, each with its test:
- **A cancel during the last copy keeps every original.** Cancel is checked again just before originals are removed. `A_cancel_during_the_last_copy_keeps_every_original`
- **Progress counts items, not paths.** "Moving 1 of 5" after "Move 5 items". `Progress_counts_items`
- **A problem with one path leaves the rest of its row.** The warning cites that path's own size. `A_problem_with_one_path_leaves_the_rest_of_the_row`
- **An unexpected error fails only that item,** and the run carries on. `An_unexpected_error_fails_only_that_item`
- **A cross-drive copy is written as `name.bytebough-partial`** and renamed after it's checked. Closing the window during a clean-up asks you to wait ("ByteBough is still cleaning up. Wait for it to finish before closing."). `A_copy_has_a_temporary_name_until_it_is_checked`
- **A moved item is relabeled where it lands.** `A_moved_cache_is_relabeled_at_its_new_place`
- **A same-drive folder rename with a file open inside shows In use,** not "needs admin". `Renaming_a_folder_with_an_open_file_is_in_use`
- **The not-enough-space text uses the size the check used.** `Not_enough_space_text_uses_the_checked_size`
- **Copying stops at the first failure,** so fewer leftover copies. `Copying_stops_at_the_first_failure`
- **The kept duplicate is checked again** after the second confirmation. If it's gone or changed (size or last-write), its copies are skipped: "Skipped: the copy being kept changed". `Copies_are_kept_when_the_kept_copy_changed`

- [ ] Write the failing tests. Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Check in the app, on the playground: a move, a cancel and a close-while-running.
- [ ] Commit: `Fix the clean-up issues left over from Phase 2`

### Task 11: Suggestions and scan leftovers

**Fixes**, each with its test:
- **Online-only OneDrive files aren't old downloads.** Recycling one removes the cloud copy and frees nothing. `Online_only_downloads_are_not_old_downloads`
- **What a group keeps is never offered by another group.** For example, a version group's newest file can't appear in Old downloads. `What_a_group_keeps_is_not_offered_elsewhere`
- **Re-saving results keeps the scan's date.** `Resaving_keeps_the_scan_date`
- **Home marks a scan that didn't finish:** "Partial scan" in the recent list. `Recent_scans_say_when_a_scan_did_not_finish`
- **Only the scan on screen stays in memory.** Others reopen from saved results. This is App-only, so it's checked in the app: scan C:, D: and E:, then compare ByteBough's memory before and after.

- [ ] Write the failing tests. Run them and confirm they FAIL. Implement. Run them and confirm they PASS, including in Docker.
- [ ] Commit: `Fix the suggestion and scan issues left over from Phases 1 and 2`

### Task 12: Phase 3 check-up and 1.0

**Files:**
- `docs/design.md`:
  - the fast scan helper and its wording
  - rule downloads in Phase 4
  - History's export
  - §7: Phase 3 is 1.0
- `README.md`: fast scan, Settings, History, First run, the theme
- new `docs/plans/phase-3-rulings.md`, from the ledger

**Steps:**
- [ ] **Safety search:**
  - only the two executors touch user files
  - the helper has no write calls except the pipe
  - no `Color="#` outside `Theme.xaml`
  - `Selection.CanSelect` covers every unknown-contents case
- [ ] **A full walkthrough on the playground, in Dark and then Light,** with you clicking Yes on the admin prompt:
  - First run
  - a fast scan
  - a never-scan folder
  - a folder marked as mine
  - a clean-up to the default folder
  - the too-big note, seen in the dialog
  - History, and the CSV
  - View in History
- [ ] **Final review** of the whole branch. Critical and Important findings get fixed test-first. Minors are listed.
- [ ] **On your OK:** merge into `main`, tag `v1.0.0`, push. Check that the draft release has `ByteBough-Setup.exe` and its `.sha256`. You press Publish.
