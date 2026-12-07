Paste everything below the line into Claude Code, from inside this folder.

---

We're building ByteBough, a Windows disk space analyzer, in this folder. Everything is already decided and written down:

- `CLAUDE.md`: stack, solution layout, safety rules and how to work (read this first and follow it throughout)
- `docs/design.md`: the full design: goals, labels, clean-up flow, Docker, installer, phases
- `docs/designs/png/`: a picture of every screen (look at all of them); `docs/designs/html/` has clickable versions

I'm learning C# and Docker through this project, so explain new things briefly as you introduce them.

Please do this, in order:

1. Read `CLAUDE.md` and `docs/design.md`, and look at every image in `docs/designs/png/`.
2. Check my machine is ready: `dotnet --version` (needs .NET 10), `git --version`, `docker --version`, and whether Docker is running. If anything is missing, tell me exactly how to install it and stop there.
3. Set up the repository: `git init`, a .NET `.gitignore`, and commit these handoff files as the first commit.
4. Write the plan for **Phase 1** (Core + standard scan + Home, Scanning and Explorer screens + Docker test container) to `docs/plans/phase-1.md`: the tasks in order, the files each one creates, and how each one is tested. Show me a short summary and **wait for my OK before writing any code**.

After I approve, build Phase 1 task by task: test-first for `ByteBough.Core`, a commit after each task, and a quick summary of what changed and how to see it. When Phase 1 is done, show me how to run the app and the Docker tests myself.

If something in the design doesn't work in practice (a library doesn't support WinUI 3, an API needs admin when we thought it didn't), stop and tell me the options rather than quietly changing the plan.
