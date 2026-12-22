# Windows validation run

Instructions for a Claude Code session running on Windows. The maintainer
develops on Linux and boots Windows only to validate. Your job is to **measure
and report**, not to fix. The report is analyzed later from Linux.

## Rules

- Do not edit source files, do not commit, do not push, do not change git state.
- Do not install anything without asking the user first. State what and where.
- If a step fails, investigate enough to explain the cause (stack trace, missing
  DLL, exit code, the first relevant error lines), record it, and continue with
  the next step. One failure must not stop the run.
- Record exact commands, exit codes and the relevant tail of output. Never
  summarize an error as "it failed".
- Write the report to `reports/windows/validation-<yyyy-MM-dd>.md` in this
  repository, plus any captures to `reports/windows/<yyyy-MM-dd>/`.

## 1. Environment

Record in the report:

- `winver` build / `[System.Environment]::OSVersion`, CPU, RAM.
- GPU model and driver version:
  `Get-CimInstance Win32_VideoController | Select Name,DriverVersion`.
- `dotnet --info` (the repository pins the SDK in `global.json`).
- Display scale (100%, 125%, 150%...) and resolution of each monitor.

## 2. Prerequisites

- The .NET SDK pinned by `global.json`. If missing, ask the user before installing.
- `SDL3.dll` (x64). Fenix loads SDL3 as a system library and Windows has none.
  If it is not on `PATH` or next to the executables, ask the user before
  downloading the official `SDL3-<version>-win32-x64.zip` from
  `https://github.com/libsdl-org/SDL/releases`. Put `SDL3.dll` in a folder such
  as `C:\fenix-native` and prepend it to `PATH` for this session only. Record
  the SDL version used.

## 3. Build and tests

Run from the repository root, each separately, recording result and duration:

```powershell
dotnet tool restore
dotnet build Fenix.slnx -c Debug
```

Tests are Expecto console apps: use `dotnet run`, never `dotnet test`.

```powershell
foreach ($p in 'Core','Layout','Dsl','Elmish','Controls','Platform') {
  dotnet run --project "tests/Fenix.$p.Tests"
  "Fenix.$p.Tests exit=$LASTEXITCODE"
}
dotnet run --project engine/tests/Fenix.Engine.Core.Tests
```

For each suite record passed/failed/errored counts and the name plus message of
every failing test.

GPU suite and headless capture:

```powershell
$env:FENIX_GPU_REQUIRED = '1'
dotnet run --project tests/Fenix.Render.Tests
Remove-Item Env:FENIX_GPU_REQUIRED
dotnet run --project engine/samples/Sample.Scene3D -- --capture reports/windows/<date>/scene3d.png --time 0.5
```

Golden image mismatches matter: record which goldens differ and by how much.

## 4. Window smoke runs

Launch each one, wait until the window is up, and ask the user to confirm what
they see before closing it. Record exit code and any console output.

| Target | Command |
|---|---|
| Counter | `dotnet run --project samples/Sample.Counter` |
| TodoApp | `dotnet run --project samples/Sample.TodoApp` |
| Dashboard | `dotnet run --project samples/Sample.Dashboard` |
| Scene3D | `dotnet run --project engine/samples/Sample.Scene3D` |

## 5. Manual checklist (ask the user, record each answer)

Ask these one group at a time and write down yes/no plus any detail.

Rendering and window:
- Text sharp, not blurry? Correct size for the display scale?
- Resize the window: does layout follow without flicker or black frames?
- Move the window to another monitor (if any) with a different scale: does it
  re-render at the right size?
- Minimize and restore: does content come back?

Input (Counter, TodoApp):
- Clicks, hover, scroll wheel, and keyboard focus with Tab work?
- Typing in a text box, including accents (`á é ñ`) and dead keys?
- Copy/paste between a Fenix text box and Notepad, both directions?
- Ctrl+A, Ctrl+Z, arrow keys, Home/End in text boxes?

## 6. Report format

```markdown
# Windows validation — <date>

## Environment
...

## Summary
| Step | Result | Notes |
|---|---|---|

## Failures
### <step>
Command, exit code, relevant output, probable cause.

## Manual checklist
...

## Suggested follow-ups
Short, concrete, ordered by impact. No code changes were made.
```

When finished, tell the user the report path. They will reboot into Linux and
continue from there.
