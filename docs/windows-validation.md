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
- `dotnet --info` (the repository pins SDK 10.0.300, roll-forward latestMinor).
- Display scale (100%, 125%, 150%...) and resolution of each monitor.

## 2. Prerequisites

- .NET SDK 10.0.300 or later 10.0.x. If missing, ask the user before installing.
- `SDL3.dll` (x64). Fenix loads SDL3 as a system library and Windows has none.
  If it is not on `PATH` or next to the executables, ask the user before
  downloading the official `SDL3-<version>-win32-x64.zip` from
  `https://github.com/libsdl-org/SDL/releases`. Put `SDL3.dll` in a folder such
  as `C:\fenix-native` and prepend it to `PATH` for this session only. Record
  the SDL version used.
- Zig is fetched by `Vezel.Zig.Sdk` through NuGet during the build; nothing to
  install manually.

## 3. Build and tests

Run from the repository root, each separately, recording result and duration:

```powershell
dotnet tool restore
dotnet build Fenix.slnx -c Debug
```

Tests are Expecto console apps: use `dotnet run`, never `dotnet test`.

```powershell
foreach ($p in 'Core','Layout','Dsl','Elmish','Controls','Designer','IDE','Platform','Ai','Terminal') {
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
| Football | `dotnet run --project engine/samples/Sample.Football` |
| Studio | `dotnet run --project src/Fenix.IDE` |

## 5. Manual checklist (ask the user, record each answer)

Ask these one group at a time and write down yes/no plus any detail.

Rendering and window:
- Text sharp, not blurry? Correct size for the display scale?
- Resize the window: does layout follow without flicker or black frames?
- Move the window to another monitor (if any) with a different scale: does it
  re-render at the right size?
- Minimize and restore: does content come back?

Input (Counter, TodoApp, Studio):
- Clicks, hover, scroll wheel, and keyboard focus with Tab work?
- Typing in a text box, including accents (`á é ñ`) and dead keys?
- Copy/paste between a Fenix text box and Notepad, both directions?
- Ctrl+A, Ctrl+Z, arrow keys, Home/End in text boxes?

Studio:
- Opens a project, designer preview renders, edits apply?
- Embedded terminal (bottom panel) starts a shell through ConPTY? Type `dir`,
  resize the panel, run `ping -t localhost` and stop it with Ctrl+C.
- Ctrl+Shift+A toggles the agent chat?

## 6. Terminal helper (ConPTY) checks

The Windows helper in `native/Fenix.Pty/windows.zig` was rewritten on Linux
and has only been cross-compiled. Confirm each point explicitly in the report:

- `dotnet run --project tests/Fenix.Platform.Tests` runs the seven
  "Pty integration (Windows)" cases instead of ignoring them. Record each one.
  "a bare program name is resolved on PATH" and "a large paste reaches the
  console without deadlocking" are new.
- Output arrives only as `Data` frames. If a test reports an invalid frame
  header, the child is writing into the helper's stdout: note it, because it
  points at the `STARTF_USESTDHANDLES` setup in `spawn`.
- Exit latency: in Studio's terminal, run `exit` and estimate how long the
  panel takes to show the session ended. It should feel immediate, not ~2 s.
- Idle CPU: with an idle shell open in Studio, `fenix-pty.exe` should show
  0% CPU in Task Manager.

## 7. Report format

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
