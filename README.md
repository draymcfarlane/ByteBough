# ByteBough handoff

Everything Claude Code needs to start building ByteBough.

## What's inside
| | |
|---|---|
| `FIRST-PROMPT.md` | The master prompt: paste it into Claude Code to start |
| `CLAUDE.md` | Standing instructions Claude Code reads automatically every session |
| `docs/design.md` | The full design |
| `docs/designs/index.html` | All 9 screens: open in a browser |
| `docs/designs/png/` | A picture of each screen |
| `docs/designs/html/` | Clickable version of each screen (sidebar and buttons work; the clean-up review dialog works) |

## How to start
1. Make a folder for the project, for example `C:\Users\<you>\Projects\ByteBough`, and unzip **the contents of this folder** into it, so `CLAUDE.md` sits at the top of the folder.
2. Make sure Docker Desktop is open and says "Engine running."
3. Open PowerShell in that folder (in File Explorer: click the address bar, type `powershell`, press Enter).
4. Run `claude`.
5. Open `FIRST-PROMPT.md`, copy everything below the line, and paste it in.

Claude Code will check your tools, set up Git, and show you a plan for Phase 1 before writing any code.
