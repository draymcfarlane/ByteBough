# ByteBough

A Windows disk space analyzer that shows what's using space **and** whether it's safe to remove.
Phase 1 scans drives and folders, labels what it finds, and lets you explore the results. Nothing is ever deleted or moved in Phase 1.

## Run the app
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

ByteBough keeps full results for the 10 most recent scans and removes its own `.bbscan` file when a scan drops off the list. Turn off **Save full results** to keep only a summary.

## Project layout
| | |
|---|---|
| `src/ByteBough.Core` | Scanning engine, labels, Explorer logic, saved results. No Windows APIs, so its tests run in Docker |
| `src/ByteBough.Windows` | Windows-only pieces: folder listing, drives, installed apps, known folders |
| `src/ByteBough.App` | The WinUI 3 app: screens and view models |
| `tests/ByteBough.Core.Tests` | xUnit tests for Core; run on Windows and Linux |
| `tests/ByteBough.Windows.Tests` | xUnit tests for the Windows pieces; Windows only, temp folders only |
| `docker/` | The test container |
| `docs/design.md` | The full design. Screens: `docs/designs/png/` (pictures) and `docs/designs/html/` (clickable) |
| `docs/plans/` | The plan for each phase |

## How this project started
`FIRST-PROMPT.md` is the master prompt that started the build in Claude Code, and `CLAUDE.md` holds the standing instructions Claude Code reads every session.
