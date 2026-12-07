# ByteBough

A Windows disk space analyzer that shows what's using space **and** whether it's safe to remove.
Full design: `docs/design.md`. Screen designs: `docs/designs/png/*.png` (pictures) and `docs/designs/html/*.html` (open in a browser; clickable).

## About the owner
- The owner is learning **C#/.NET and Docker** to apply for developer jobs. Build the app, and also teach along the way: when you introduce something new (a Docker concept, an MVVM pattern, a Windows API), explain it in two or three plain sentences.
- Keep explanations practical. Skip theory nobody asked for.

## Stack (decided; don't change without asking)
- .NET 10, C#, **WinUI 3** (Windows App SDK, unpackaged), MVVM with **CommunityToolkit.Mvvm**
- Charts: **LiveCharts2** (WinUI)
- Tests: **xUnit** for `ByteBough.Core`
- Installer: **Inno Setup** producing `ByteBough-Setup.exe`
- Docker: test container now; GitHub Actions in phase 2; rules service (ASP.NET Core + PostgreSQL) in phase 4

## Solution layout
```
ByteBough.sln
src/ByteBough.Core        net10.0, NO Windows APIs: model, labels, duplicates, versions, suggestions, clean-up plan/log
src/ByteBough.Windows     net10.0-windows: scanners, installed apps, Recycle Bin/move executor, drives, elevation
src/ByteBough.App         WinUI 3 app: screens + view models
tests/ByteBough.Core.Tests xUnit; must pass on Linux (Docker) and Windows
tests/ByteBough.Windows.Tests xUnit for ByteBough.Windows; Windows only (not in Docker), temp folders only
docker/                   Dockerfile(s) + compose for tests
docs/                     design.md, designs/
```

## Safety rules (never break these)
1. Nothing is deleted or moved without **two confirmations**: the review dialog, then a second dialog restating the exact action ("Move 5 items (10.7 GB) to the Recycle Bin?").
2. **Never delete permanently.** Clean-up goes to the Recycle Bin or a folder the user picks. Items the Recycle Bin can't take (too big, network or some removable drives) are **skipped** and called out, never deleted.
3. **System items can't be selected** anywhere (checkbox disabled).
4. Moves across drives: copy, verify, and remove originals **only after every copy succeeded**.
5. Every clean-up action is appended to the local log (`%LOCALAPPDATA%\ByteBough\cleanup-log.jsonl`).
6. No telemetry. File names and paths never leave the PC.
7. During development, **never run clean-up code against the owner's real files.** Test it against temporary folders (the fake-drive generator) only.

## How to work
- Work in the phases from `docs/design.md` §7. Before each phase, write a short plan (tasks, files, how you'll test) to `docs/plans/phase-N.md` and wait for the owner's OK.
- Core logic is **test-first**: write the failing xUnit test, then the code.
- Small commits with clear messages. Check `dotnet build` and `dotnet test` pass before each commit.
- Match the designs' layout and wording. Use native WinUI controls and Mica instead of copying the hand-drawn window chrome. Accent color #5BD68A.
- When something needs a decision the design doc doesn't cover and the answer changes what gets built, ask. Otherwise make a sensible call and note it in the plan.

## Commands
- Build: `dotnet build`
- Tests (Windows): `dotnet test`
- Tests (Docker): `docker compose -f docker/compose.yaml run --rm tests`
- Run the app: `dotnet run --project src/ByteBough.App`
