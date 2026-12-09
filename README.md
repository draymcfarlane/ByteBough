<p align="center">
  <a href="https://github.com/draymcfarlane/ByteBough/releases/latest"><img src="docs/readme/banner.svg" alt="ByteBough: see what's filling your drives, and what's safe to clear" width="100%"></a>
</p>

<p align="center">
  <a href="https://github.com/draymcfarlane/ByteBough/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/draymcfarlane/ByteBough?label=download&color=5BD68A&style=for-the-badge"></a>
  <a href="https://github.com/draymcfarlane/ByteBough/actions/workflows/ci.yml"><img alt="Build status" src="https://img.shields.io/github/actions/workflow/status/draymcfarlane/ByteBough/ci.yml?branch=main&label=build&style=for-the-badge"></a>
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-4FD1C5?style=for-the-badge">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-7FA7F5?style=for-the-badge"></a>
</p>

<p align="center">
  <b>A Windows disk space analyzer that shows what's using space, and whether it's safe to remove.</b><br>
  <a href="#install">Download for Windows</a> ·
  <a href="#how-to-use-it">How to use it</a> ·
  <a href="#design-and-theme">Design and theme</a> ·
  <a href="#how-it-fits-together">How it fits together</a>
</p>

<p align="center"><img src="docs/readme/wave.svg" width="100%" alt=""></p>

## What it does

<table>
  <tr>
    <td width="33%" valign="top">
      <h3>1 · Scan</h3>
      See every drive and folder by size, as a tree with a chart beside it. Fast scan reads a whole drive in seconds.
    </td>
    <td width="33%" valign="top">
      <h3>2 · Understand</h3>
      Every folder gets a label: part of Windows, an installed app, app data, a cache, or yours. Click one to see why.
    </td>
    <td width="33%" valign="top">
      <h3>3 · Clean up safely</h3>
      Tick what to remove and confirm twice. It goes to the Recycle Bin or a folder you pick, never deleted for good.
    </td>
  </tr>
</table>

<p align="center"><img src="docs/readme/explorer.png" alt="ByteBough's Explorer: a folder tree with labels and sizes, a size donut, and the details of report_v12.docx, labeled Likely version because report_v13.docx is newer" width="100%"></p>
<p align="center"><sub><b>Explorer.</b> Every row has a label, and the panel on the right says why it got that label.</sub></p>

- **Labels you can trust.** ByteBough knows Windows' own folders, the apps you have installed, where apps keep their data, and common caches that are safe to clear. Anything it doesn't recognize says *Unknown* instead of guessing.
- **Suggestions.** Safe caches, exact duplicates (matched by contents, not just names), older versions of the same file (`report_v1` … `report_v12`), downloads you haven't opened in a year, and your biggest files.
- **Can't break Windows.** System items can't be ticked anywhere, and nothing moves without two confirmations.
- **Never permanent.** Clean-up goes to the Recycle Bin or a folder you pick. Anything the Recycle Bin can't take is skipped and listed, never deleted.
- **History.** Every clean-up is logged: what went, where it went, and how much space it freed. Export it as a CSV.
- **Private.** No accounts and no telemetry. File names and paths never leave your PC.

<p align="center"><img src="docs/readme/wave.svg" width="100%" alt=""></p>

## Install

1. Download `ByteBough-Setup.exe` from the newest release on the [Releases page](https://github.com/draymcfarlane/ByteBough/releases/latest). Windows may warn that the installer isn't code-signed yet: choose **More info › Run anyway**.
2. Run it and keep **Install for all users** (Windows asks for admin permission). Fast scan needs this. *Install for me only* works without admin, but every scan is then a standard scan.
3. Open ByteBough from the Start menu.

ByteBough checks for updates when it starts. When there's a new version, it shows what's new, checks the download against the release's `.sha256` file and runs the installer. You can turn this off in **Settings › Updates**. Each release also has `ByteBough-Setup.exe.sha256` if you want to check the file yourself:

```powershell
(Get-FileHash .\ByteBough-Setup.exe -Algorithm SHA256).Hash
```

<p align="center"><img src="docs/readme/wave.svg" width="100%" alt=""></p>

## How to use it

### 1. Pick a drive or a folder

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/readme/welcome.png" alt="The first-run welcome: Scan, Understand, Clean up safely, and a choice to turn on fast scan" width="100%"><br><sub>The first time it opens, ByteBough asks about fast scan.</sub></td>
    <td width="50%" align="center"><img src="docs/readme/home.png" alt="Home: each drive's used and free space with a Scan button, Scan a folder, and Recent scans" width="100%"><br><sub>Home lists your drives and recent scans.</sub></td>
  </tr>
</table>

Click **Scan C:** (or any drive), or **Scan a folder…** to look at just one folder. Saved scans reopen from **Recent scans** without scanning again.

**Fast scan** reads the drive's own file index instead of opening every folder, so a full drive takes seconds instead of minutes. It asks for admin permission once each time you start ByteBough. Only a small read-only helper runs as admin; the window and clean-up never do. USB sticks formatted FAT32 or exFAT, network folders, and folders reached through a link use the standard scan, with a note saying why.

### 2. Find what's using space

Expand folders in **Explorer** to see what's inside, largest first. The donut shows what fills the folder you're in. Click any row to see its size, file count, last change and why it got its label.

| Label | What it means |
| --- | --- |
| **System** | Part of Windows. It can't be ticked. |
| **Installed apps**, or the app's name | A program's own folder. Uninstall it in Windows Settings instead. |
| **App data**, **App files** | Settings and data that apps keep for you. |
| **Cache · safe**, **Temp · safe** | Files apps rebuild on their own. Clearing them is safe. |
| **Your files** | Your documents, pictures and videos, plus any folder you mark as yours in Settings. |
| **Duplicate**, **Likely version**, **Old download** | Added by Suggestions: copies, older versions and old downloads. |
| **Unknown** | ByteBough doesn't recognize it. Find out what it's for before you remove it. |

### 3. Let ByteBough suggest

<p align="center"><img src="docs/readme/suggestions.png" alt="Suggestions: Duplicates (photo.jpg 3 copies, holiday.mov 2 copies), Likely versions (report_v1 … report_v12, keeping report_v13), and Largest files, with You could free up to 14.2 MB" width="100%"></p>

**Suggestions** groups what you could clear: **Safe caches**, **Duplicates**, **Likely versions**, **Old downloads** and **Largest files**. Each item says what it keeps (the newest version, one copy of each duplicate). Nothing is ticked until you tick it.

### 4. Clean up, and confirm twice

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/readme/review.png" alt="Step 1 of 2: Clean up 3 items (12.4 MB), untick anything to keep, choose Recycle Bin or another folder" width="100%"><br><sub><b>Step 1:</b> untick anything you want to keep, and pick where it goes.</sub></td>
    <td width="50%" align="center"><img src="docs/readme/confirm.png" alt="Step 2 of 2: Move 3 items (12.4 MB) to the Recycle Bin?" width="100%"><br><sub><b>Step 2:</b> a second dialog says exactly what will happen.</sub></td>
  </tr>
</table>

- Items go to the **Recycle Bin**, or to **another folder** you pick (handy for moving old files to a bigger drive).
- Moves to another drive copy everything first, check the copies, and remove the originals only after every copy succeeded.
- Anything the Recycle Bin can't take (too big, or on a network drive or a drive without one) is skipped and listed, never deleted.
- The scan updates straight away, without scanning again.

### 5. See where everything went

<p align="center"><img src="docs/readme/history.png" alt="History: two clean-ups to the Recycle Bin, 19.8 MB freed in total, one opened to show each file it moved" width="100%"></p>

**History** lists every clean-up, newest first, with where each file went. **Open Recycle Bin** or **Open folder** takes you there to restore something, and **Export log (.csv)** saves the whole log in a file that's safe to open in Excel.

### Settings

- **Scanning:** turn fast scan on or off, and list folders never to scan.
- **Scan results:** save full results so scans reopen instantly, and choose where they're saved.
- **Clean-up:** the default destination, and whether to skip files too big for the Recycle Bin.
- **Labels:** mark folders as yours, so they're never offered as caches or app files.
- **Updates** and **Appearance** (System, Dark or Light).

Everything ByteBough keeps stays on your PC, in `%LOCALAPPDATA%\ByteBough`: settings, recent scans, saved results (`.bbscan`) and the clean-up log (`cleanup-log.jsonl`).

<p align="center"><img src="docs/readme/wave.svg" width="100%" alt=""></p>

## Design and theme

ByteBough is a native Windows 11 app, built with WinUI 3 and Fluent controls. The window uses Mica, so it picks up a hint of your desktop wallpaper. The sprout logo and the accent green (#5BD68A) carry through buttons, checkboxes, progress bars and the navigation.

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/readme/theme-dark.png" alt="Explorer in the dark theme" width="100%"><br><sub><b>Dark</b></sub></td>
    <td width="50%" align="center"><img src="docs/readme/theme-light.png" alt="The same Explorer view in the light theme" width="100%"><br><sub><b>Light</b></sub></td>
  </tr>
</table>

- **Follows Windows, or your choice.** **Settings › Appearance** offers System, Dark or Light, and switches straight away.
- **Readable in both themes.** The light theme uses a deeper green (#1E7F46) and deeper chart colours, so text and slices keep their contrast on a white background.
- **Colour means something.** Label chips are red for Windows, teal for caches that are safe to clear, blue for apps and duplicates, purple for likely older versions, amber for old downloads, and grey for your files and anything unknown. Every label is also written out, so nothing relies on colour alone, and every chip's text passes a 4.5:1 contrast check in both themes.
- **Calm by default.** Nothing is ticked until you tick it, and system items show their checkbox greyed out.

<p align="center"><img src="docs/readme/palette.svg" alt="The palette: accent 5BD68A and chart colours F5B95F, 4FD1C5, 7FA7F5, C9A0F5, F49AC1, 6B7280 in dark; accent 1E7F46 and E09B2D, 2AA79A, 4F7FE3, 9A68DA, DC6A9E, 9AA1AB in light" width="100%"></p>

The screens were designed before any code was written. Every screen's design is in [`docs/designs/png`](docs/designs/png) (pictures) and [`docs/designs/html`](docs/designs/html) (clickable), and the full design is in [`docs/design.md`](docs/design.md).

<p align="center"><img src="docs/readme/wave.svg" width="100%" alt=""></p>

## How it fits together

```mermaid
flowchart TB
  you(["You"]) --> window["ByteBough window<br/>runs as you"]
  window -- "standard scan" --> drives[("Your drives")]
  window -- "fast scan: one admin prompt" --> helper["Fast scan helper<br/>read-only"]
  helper -- "reads the drive index" --> drives
  helper -- "private pipe" --> window
  window <--> core["ByteBough.Core<br/>labels · suggestions · duplicates · versions"]
  window -- "two confirmations" --> cleanup{{"Clean-up"}}
  cleanup -- "move" --> bin[("Recycle Bin<br/>or your folder")]
  cleanup -- "one line per item" --> log[("Clean-up log")]
  log --> history["History"]
  tag(["Version tag"]) --> ci{{"GitHub Actions"}}
  ci -- "build, test, installer" --> releases[("Releases")]
  releases -- "update check" --> window
  classDef green fill:#5BD68A,stroke:#1E7F46,color:#0B1F13
  classDef teal fill:#4FD1C5,stroke:#2AA79A,color:#062B27
  class window,helper,core green
  class cleanup,ci teal
```

- **The window runs as you, never as admin.** Fast scan starts one small helper as admin: ByteBough.exe in a read-only mode that reads the drive's index and sends it back over a private pipe, which the network can't reach and which checks it's talking to its own helper. The helper closes with ByteBough. Because the helper is ByteBough.exe itself, it only runs from a folder that only administrators can change (an all-users install).
- **`ByteBough.Core` has no Windows code.** Labels, suggestions, duplicate matching, version guessing, the clean-up plan and the log are plain .NET, so their tests also run on Linux in Docker.
- **Clean-up checks before it acts.** Just before anything moves, each item is checked again. Anything that's gone, too big for the Recycle Bin, on a drive without one, or whose kept copy changed since the scan is skipped and reported. Every result is written to the log.
- **Releases** are built by GitHub Actions from a version tag: it builds and tests on Windows, runs the Core tests on Linux, builds the installer and creates a draft release with `ByteBough-Setup.exe` and its `.sha256`.

## Build it yourself

You need Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/ByteBough.App                  # run the app
dotnet test                                             # all tests, on Windows
docker compose -f docker/compose.yaml run --rm tests    # Core tests on Linux (Docker Desktop)
dotnet run tools/make-playground.cs                     # make a folder of test files to clean up
./installer/build-installer.ps1 -Version 1.0.1          # build the installer (needs Inno Setup 6)
```

The playground is `%USERPROFILE%\ByteBough-Playground`, about 230 MB of copies, versions and old files to try clean-up on. Development builds can only clean up inside it (and the tests' temp folder); anything else shows *Blocked: development build* and is left alone. To publish a release, push a tag like `v1.0.1` on `main`, then press **Publish** on the draft release.

| Folder | What's in it |
| --- | --- |
| `src/ByteBough.Core` | Scanning engine, labels, suggestions, duplicates, the clean-up plan and log, History, settings and update checks. No Windows APIs |
| `src/ByteBough.Windows` | Folder listing, fast scan's drive index reader and admin helper, drives, installed apps, Recycle Bin and move clean-ups |
| `src/ByteBough.App` | The WinUI 3 app: screens and view models |
| `tests/` | xUnit tests for Core (Windows and Linux) and for the Windows pieces (Windows only, temp folders only) |
| `docker/` | The Linux test container |
| `installer/` | The Inno Setup script and `build-installer.ps1` |
| `tools/` | The playground maker and a fake update feed for testing updates |
| `docs/` | The design, screen designs, each phase's plan, and the images in this README |
| `.github/workflows/` | Build, test and release |

<p align="center"><img src="docs/readme/wave.svg" width="100%" alt=""></p>

<p align="center"><sub>Built by Dray McFarlane · <a href="https://drayspo.com">drayspo.com</a></sub></p>
