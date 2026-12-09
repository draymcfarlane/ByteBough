# ByteBough

A Windows disk space analyzer that shows what's using space **and** whether it's safe to remove.
It scans drives and folders, labels what it finds, suggests what you could clear (caches, old installers, duplicates, older versions of the same file), and cleans up to the Recycle Bin or a folder you pick. It never deletes anything permanently.

## Install
1. Download `ByteBough-Setup.exe` from the [Releases page](https://github.com/draymcfarlane/ByteBough/releases).
2. Run it. By default it installs for all users, so Windows asks for admin permission (updates ask again). You can choose to install only for your account instead, which needs no admin, but then fast scan isn't available.
3. Pick where to install it. Any local drive works; your settings, saved scans and the clean-up log stay in `%LOCALAPPDATA%\ByteBough` either way. For fast scan, keep the suggested Program Files folder (or another folder only administrators can change). Updates go into the same folder. To move ByteBough later, uninstall it and install it again.

**"Windows protected your PC"**: the installer isn't code-signed yet, so Microsoft Defender SmartScreen warns about it. Click **More info**, check the publisher line says *Unknown publisher* and the file came from the Releases page above, then click **Run anyway**. Each release also has `ByteBough-Setup.exe.sha256` if you want to check the download:

```powershell
(Get-FileHash .\ByteBough-Setup.exe -Algorithm SHA256).Hash
```

ByteBough checks for updates when it starts (turn that off in **Settings → Updates**). When there's a new version it offers to download it, checks it against the release's `.sha256`, and runs the installer.

## First run
The first time ByteBough opens it shows a short welcome and asks whether to turn on **fast scan**. You can change that any time in Settings.

## Fast scan
Fast scan reads a drive's file index directly, so a full drive takes seconds instead of minutes (it helps most when the drive hasn't been read recently). It works on local NTFS drives, which is nearly every Windows drive; USB sticks formatted FAT32 or exFAT, network folders, and folders reached through a junction or symbolic link use the standard scan with a note saying why.

Reading the index needs admin rights, so the first fast scan after you start ByteBough shows Windows' admin prompt. Only a small helper runs as admin: ByteBough.exe started in a special mode that reads the drive read-only, sends the index back over a private pipe, and closes with ByteBough. The window, Explorer and clean-up never run as admin. If you say No, that scan runs as a standard scan.

Because the helper is ByteBough.exe itself, fast scan needs ByteBough installed **for all users** (Setup's default, in Program Files). A "just me" install lives in a folder any program running as you can change, so there fast scans run as standard scans, with a note saying why.

## Clean-up and its safety rules
Tick items in **Explorer** or **Suggestions**, then **Clean up…**:

- Nothing moves without two confirmations: the review (untick anything you want to keep, pick Recycle Bin or a folder), then a second dialog that says exactly what will happen.
- Never permanent: items go to the Recycle Bin or to the folder you pick. Anything the Recycle Bin can't take (too big, network and some removable drives) is skipped and listed, never deleted.
- System items can't be ticked anywhere.
- Moves to another drive copy everything first, check the copies, and remove the originals only after every copy succeeded.
- Every action is written to `%LOCALAPPDATA%\ByteBough\cleanup-log.jsonl`.

The **Result** page shows what happened to each item, and the scan updates without rescanning.

## History
**History** lists every clean-up, newest first: what went, how much space it freed, and where each item went (the Recycle Bin or your folder), with **Open Recycle Bin** or **Open folder**. Anything that didn't go says why. **Export log (.csv)** saves the whole log to a file you pick; it's safe to open in Excel, and ByteBough asks first if the folder syncs to the cloud. Restoring is done in the Recycle Bin or the folder itself.

## Settings
- **Scanning:** fast scan on or off, and folders never to scan (they show as *Not scanned*, and they and the folders above them can't be ticked as a whole).
- **Scan results:** save full results so you can reopen a scan without scanning again, and where to save them.
- **Clean-up:** the default destination (Recycle Bin or a folder), and whether to skip files too big for the Recycle Bin instead of asking.
- **Labels:** mark folders as yours, so they're labeled *Your files* and never offered as caches or app files.
- **Updates:** check for updates automatically.
- **Appearance:** System (follows Windows), Dark or Light. It switches straight away.

## Try it safely: the playground
To try suggestions and clean-up on throwaway files instead of your own:

```powershell
dotnet run tools/make-playground.cs
```

It fills `%USERPROFILE%\ByteBough-Playground` with about 230 MB of messy test files: copies, duplicates, numbered versions, a big video and files dated two years back. Scan that folder with **Scan a folder…**. Running the tool again resets the playground. It only ever touches that one folder, and it leaves it alone if ByteBough didn't make it.

**Development builds** (Debug) can only clean up inside the playground and `%TEMP%\ByteBough.Tests`; anything else shows *Blocked: development build* and is left alone. Release builds (the installer) have no such lock.

## Run the app from source
You need Windows 10 or 11 and the .NET 10 SDK.

```powershell
dotnet run --project src/ByteBough.App
```

The first build takes a minute or two. Pick a drive or **Scan a folder…** on Home, then explore the results.

## Run the tests
On Windows (both test projects: `ByteBough.Core.Tests` and `ByteBough.Windows.Tests`):

```powershell
dotnet test
```

In Docker, on Linux (Core tests only; Docker Desktop must be running):

```powershell
docker compose -f docker/compose.yaml run --rm tests
```

The Docker image is rebuilt on every run, so it always tests the current code.

## Where ByteBough keeps its files
Everything stays on your PC; nothing is sent anywhere.

| File | Where |
|---|---|
| Settings | `%LOCALAPPDATA%\ByteBough\settings.json` |
| Recent scans list | `%LOCALAPPDATA%\ByteBough\recent-scans.json` |
| Saved scan results (`.bbscan`) | `%LOCALAPPDATA%\ByteBough\scans`, or the folder you pick in **Settings → Scan results** |
| Clean-up log (one JSON line per item) | `%LOCALAPPDATA%\ByteBough\cleanup-log.jsonl` |

ByteBough keeps full results for the 10 most recent scans and removes its own `.bbscan` file when a scan drops off the list. Turn off **Save full results** to keep only a summary.

## Make a release
Releases are built by GitHub Actions from a version tag on `main`:

```powershell
git checkout main
git pull
git tag v1.0.1
git push origin v1.0.1
```

The workflow (`.github/workflows/ci.yml`) builds and tests, builds the installer with that version, and creates a **draft** release with `ByteBough-Setup.exe` and `ByteBough-Setup.exe.sha256`. Open the draft on the Releases page, check it, and press **Publish**. Installed copies only see a release once it's published.

To build the installer on your own PC (needs Inno Setup 6: `winget install JRSoftware.InnoSetup`):

```powershell
./installer/build-installer.ps1 -Version 1.0.1
```

It writes `artifacts\ByteBough-Setup.exe`.

## Project layout
| | |
|---|---|
| `src/ByteBough.Core` | Scanning engine, labels, Explorer logic, suggestions, duplicates, the clean-up plan and log, History and its CSV, saved results, the drive index format, settings, update checks. No Windows APIs, so its tests run in Docker |
| `src/ByteBough.Windows` | Windows-only pieces: folder listing, the fast scan's MFT reader and its admin helper, drives, installed apps, known folders, the Recycle Bin and move clean-ups |
| `src/ByteBough.App` | The WinUI 3 app: screens and view models. The same exe runs as the fast scan helper when started with `--index-helper` |
| `tests/ByteBough.Core.Tests` | xUnit tests for Core; run on Windows and Linux |
| `tests/ByteBough.Windows.Tests` | xUnit tests for the Windows pieces; Windows only, temp folders only |
| `tools/make-playground.cs` | Makes the playground of test files |
| `installer/` | The Inno Setup script and `build-installer.ps1` |
| `docker/` | The test container |
| `docs/design.md` | The full design. Screens: `docs/designs/png/` (pictures) and `docs/designs/html/` (clickable) |
| `docs/plans/` | The plan for each phase, and the decisions made while building it (`phase-N-rulings.md`) |

## How this project started
`FIRST-PROMPT.md` is the master prompt that started the build in Claude Code, and `CLAUDE.md` holds the standing instructions Claude Code reads every session.
