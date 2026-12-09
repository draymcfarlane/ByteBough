# ByteBough: Design

*Status: approved for building · 2026-12-07*
*Screens: `docs/designs/` (open `docs/designs/index.html`), also on the [design canvas](https://claude.ai/artifact/GR3XNqujS2U6VbAVfgeL2y)*

## 1. Why this exists

Drives fill up and the owner can't tell what's using the space, or whether it's safe to delete. Folders start organized, then upkeep stops and Downloads becomes the dumping ground. Existing tools (WinDirStat, WizTree, TreeSize) show **what's big**. ByteBough also answers **"what is this, and can I remove it?"**

What blocks deletion today, in the owner's words:
- not knowing whether **another app needs it**
- not knowing whether it's a **system folder/file**
- **piled-up versions** ("13 different drafts") that were never cleaned up

ByteBough is also a learning project: the owner wants hands-on experience with **C#/.NET and Docker** for software-developer job applications.

## 2. Goals, non-goals, anti-goals

**Goals (v1)**
- Scan a whole drive or one folder, and show sizes as an expandable folder tree plus a pie chart of the selected folder.
- Label every item: System · App-owned (which app) · Cache (safe) · Temp · Old downloads · Likely versions · Duplicate · Your files. Each label comes with a one-line **"why this label."**
- A Suggestions page that groups clean-up candidates by kind.
- Safe clean-up: the user ticks items, reviews them, and they go to the **Recycle Bin** or **another folder** the user picks.

**Non-goals (v1)**
- Automatic or scheduled cleaning, and watching folders for new clutter (a possible later feature).
- macOS or Linux versions.
- Organizing files into folders for the user.

**Anti-goals (failure even if everything else works)**
- Deleting anything without two explicit confirmations.
- Permanently deleting anything **silently**. Items that can't go to the Recycle Bin are called out and skipped unless the user moves them to a folder instead.
- Letting the user select System items at all.
- Sending file names, paths or usage data off the PC.

## 3. Approaches considered

| | Tauri (Rust + React/TS) | **C# / .NET + WinUI 3 (chosen)** |
|---|---|---|
| Strengths | Designs port directly; best chart libraries; tiny installer; fast Rust scanning | One language; native Windows 11 look; easiest access to Windows features (Recycle Bin, folder picker, icons); top-tier debugging |
| Costs | Two languages; steep Rust learning curve; non-native look | Screens rebuilt by hand in XAML; fewer chart options; larger installer; Windows-only |

**Chosen: C# / .NET 10 + WinUI 3**, picked by the owner for the native Windows feel and having one language to learn. Electron was rejected: heavy, and no advantage here.

## 4. Architecture

A single .NET solution with four projects:

```
ByteBough.sln
├─ src/ByteBough.Core        net10.0, cross-platform: no Windows APIs
│    scan tree model, size roll-up, labeling engine, duplicate finder,
│    version grouper, suggestions, clean-up plan + log model
├─ src/ByteBough.Windows     net10.0-windows: Windows-only services
│    scanners, installed-app lookup, Recycle Bin / move executor,
│    drive info, admin elevation
├─ src/ByteBough.App         WinUI 3 app (MVVM, CommunityToolkit.Mvvm)
│    the 9 screens, view models, charts
└─ tests/ByteBough.Core.Tests  xUnit; runs on Linux in Docker and on Windows
```

**Why Core is separate:** all the decision logic (labels, duplicates, versions, suggestions) can be tested anywhere, including inside a Linux container. Windows-specific code is kept thin and behind interfaces (`IFileSystemScanner`, `ICleanupExecutor`, `IInstalledAppsProvider`).

### Scanning
- **Standard scan** (default, no admin): parallel directory enumeration (`FindFirstFileExW` with large fetch, or `System.IO.Enumeration`). Skips reparse points and junctions so nothing is counted twice. Access-denied folders are recorded as "couldn't read," not as errors.
- **Fast scan** (opt-in, local NTFS drives): reads the drive's file index (the Master File Table) to build the tree in seconds. Same output model as the standard scan. *(Built in Phase 3: `FSCTL_QUERY_FILE_LAYOUT` was tried first but wasn't faster than the standard scan, so the raw MFT is read.)*
  - **Only a small index helper runs as admin.** It's ByteBough.exe started in a special mode, the first time you fast-scan after starting ByteBough; that's when Windows asks. Because it's ByteBough.exe itself, it only starts from a folder only admins can change: Setup installs for all users (Program Files) by default, and a "just me" install scans the standard way with a note. It opens the drive read-only, accepts nothing but a drive root like `C:\`, writes only to a named pipe that only your account can open, and exits when ByteBough closes. The window, Explorer and clean-up never run as admin.
  - Settings says: "Reads the drive's file index directly. Windows asks for admin permission the first time you scan after starting ByteBough."
  - If you say No to the prompt, or the drive isn't a local NTFS drive (FAT32 or exFAT USB sticks, network folders), or the folder is reached through a junction, symbolic link or mount point, that scan runs as a standard scan with a note saying why.
  - A link whose kind fast scan can't read (NTFS stored its details outside the folder's record, so it could be a junction or a OneDrive folder) is treated like a folder ByteBough couldn't read.
- **Never-scan folders** (Settings) show as **Not scanned**, with no size. They, and the folders above them, can't be ticked as a whole. So do folders ByteBough couldn't read, and the folders above them.
- Results **stream** to the UI while scanning: progress, counts, current path, biggest-so-far.
- Sizes are **size on disk**, with logical size also shown in details. Hard links are counted once.
- Cancel works at any time.

### Labeling engine (Core)
Rules are data, in a versioned `rules.json` shipped with the app, so the future rules service can update them without an app release. Every label carries a `reason` string shown in the UI.

| Label | How it's decided (v1) | Selectable? |
|---|---|---|
| System | Known paths: `C:\Windows`, `pagefile.sys`, `hiberfil.sys`, `swapfile.sys`, `System Volume Information`, `$Recycle.Bin`, `ProgramData\Microsoft\Windows`, plus files with the system attribute in the drive root | **Never** |
| App-owned | `InstallLocation` from the registry Uninstall keys (HKLM, HKLM WOW6432Node, HKCU); AppData folders matched to an installed app's name or publisher by rule | Yes, with a warning that the app may break |
| Cache (safe) | Rule list (npm/yarn/pip/NuGet caches, browser caches, Steam shader cache, `…\Temp` older than 7 days, etc.), each with a "rebuilds itself" reason | Yes |
| Old downloads | In `Downloads` and last opened more than 12 months ago (falls back to last-modified when last-access isn't tracked); installers whose app is already installed | Yes |
| Likely versions | Same folder, names that normalize to one base (`_v2`, `(1)`, `final`, `final2`, `FINAL_real`, dates); the newest is kept. Always marked **"likely"** | Yes; the newest is never pre-ticked |
| Duplicate | Identical size → first/last 64 KB hash → full hash. Exact matches only | Yes; one copy is always kept |
| Your files | Everything else under the user profile, and everything inside a folder you mark as yours in Settings | Yes |
| Another account's files | A folder directly inside `C:\Users` that isn't yours, `Public`, `Default`, `Default User` or `All Users` (fast scan can see inside them) | **Never** |
| Not scanned | A folder on Settings' never-scan list: listed, never read, no size | **Never**, nor the folders above it |

### Clean-up (Windows project)
1. The user ticks items in the Explorer tree or on Suggestions. System items have disabled checkboxes.
2. **Review dialog:** a checkbox per item (untick to keep), destination **Recycle Bin** (default) or **Move to folder**, picked with the standard Windows folder picker (`FolderPicker`).
3. **Pre-checks** flag items the Recycle Bin can't take (bigger than the bin's limit, network drives, some removable drives). They are skipped when the destination is the Recycle Bin, never deleted outright.
4. **Second confirmation** restates the exact action, e.g. "Move 5 items (10.7 GB) to the Recycle Bin?"
5. Execution: Recycle Bin via `IFileOperation` with recycle flags. Moves within the same drive are renames. Moves across drives copy, verify the size, and delete originals **only after every copy succeeds**. Progress is shown; failures are reported per item.
6. Every action is appended to a **local log** (JSON Lines in `%LOCALAPPDATA%\ByteBough\`): what, where from, where to, size, result.
7. **History** lists each clean-up, newest first, with where each item went and why anything didn't go. **Export log (.csv)** saves the whole log to a file you pick. Cells that Excel could run as a formula get a `'` in front, and if the folder you pick syncs to the cloud or is on a network, ByteBough asks first, because the file holds every cleared path.

### Screens (see `docs/designs/`)
0 First run · 1 Home (drive picker) · 2 Scanning · 3 Explorer (tree + pie + details + selection bar) · 4 Suggestions · 5 Clean-up review (2 steps) · 6 Result · 7 History · 8 Settings.
The designs (dark, green accent #5BD68A) are the starting point. Native WinUI controls and Mica replace the hand-drawn window chrome. Light and dark themes follow Windows by default; Settings → Appearance can pin Dark or Light, and the switch is immediate.
First run shows once, with no sidebar: a welcome, the three steps, and a choice to turn fast scan on or keep the standard scan.
Charts: **LiveCharts2** (WinUI) for the pie/donut; clicking a slice drills into that folder. Long trees use a **virtualized, flattened list** so a million-entry drive stays smooth.

### Settings (v1)
Fast scan on/off · folders to never scan · save full scan results, and where · default destination (Recycle Bin or a folder) · skip items too big for the Recycle Bin · folders marked as yours · automatic update checks on/off · theme (System, Dark, Light). "Confirm twice" is shown as always on.
Rule updates on/off, "Check for new rules" and "Last updated" need the rules service, so they wait for Phase 4 and are hidden in 1.0.

### Privacy
No telemetry. The app makes two kinds of network call, and neither sends anything about your files:
- **The update check** asks GitHub Releases for the newest version when the app starts and every 6 hours. It sends only the app's version. You can turn it off in Settings. The installer is downloaded only after you click **Update now**, and it's checked against the release's SHA-256 before it runs.
- **Rule downloads** (one-way) come with the rules service in Phase 4. Version 1.0 has none.

The History CSV export writes only where you choose, and asks first if that folder syncs to the cloud or is on a network.

Paths never leave the PC.

## 5. Docker and CI

1. **Test container** (phase 1): `tests/` runs in `mcr.microsoft.com/dotnet/sdk:10.0` via `docker compose run tests`. A **fake-drive generator** builds messy folder trees (duplicates, `report_v1…v13`, caches, old files) for the labeling and suggestion tests.
2. **GitHub Actions** (phase 2): the Linux job runs the test container on every push; the `windows-latest` job builds the app and the installer and uploads `ByteBough-Setup.exe` as an artifact.
3. **Rules service** (phase 4, optional): ASP.NET Core minimal API + PostgreSQL in Docker Compose, serving `rules.json` versions; the app checks it for updates.

## 6. Installer
A standard **setup .exe**: an unpackaged WinUI 3 app (self-contained Windows App SDK) wrapped with **Inno Setup**. It gives a Start-menu entry, an uninstaller, and per-user or machine install. *(Builder's call between Inno Setup and Velopack; Inno Setup is the default because it's simple and gives the classic setup wizard.)*

## 7. Phases
1. **Core + standard scan + Explorer**: Home, Scanning, Explorer with tree, pie and details. Labels for System, App-owned, Cache and Your files. Docker test container.
2. **Suggestions + clean-up**: duplicates, versions, old downloads; review dialog, Recycle Bin/move, Result, log. GitHub Actions + installer.
3. **Polish**: fast (MFT) scan, History, Settings, First run, light theme. **The end of Phase 3 is ByteBough 1.0.0**, the first public release.
4. **Later** (after 1.0): rules service and rule downloads, watching for new clutter.

## 8. Calls made without the owner (check these)
- .NET 10 + WinUI 3 + CommunityToolkit.Mvvm; LiveCharts2 for charts.
- Standard scan is the default; fast scan is opt-in because it needs admin.
- "Old" means not opened in 12 months; caches count once they're older than 7 days (Temp).
- Logs stay local in JSON Lines; nothing is uploaded.
- Inno Setup for the installer.
- The newest version is always kept, and never pre-ticked, in "Likely versions."

## 9. Left to the builder
Exact MFT-reading approach; tree virtualization technique; hashing library; rule file schema details; project folder names beyond those above.
