# Continuous integration

`.github/workflows/ci.yml` runs the Fenix build matrix on every push, every pull
request and on demand (`workflow_dispatch`). The workflow is authored but has
not run: this checkout has no git remote, so there is no CI history and no job
is green yet. See [Known limitations](#known-limitations).

## What the matrix covers

All jobs run the same restore, build and test steps. Only the desktop smoke
step is platform-specific.

| Runner | Build and tests | Desktop smoke |
|---|---|---|
| `ubuntu-latest` | `Fenix.slnx` Debug build, 9 Expecto suites, format check, Silk grep gate | IDE, `Sample.TaskTracker` and `Sample.Counter` under `xvfb-run` with `SDL_VIDEODRIVER=x11`; the log must contain `First frame rendered successfully` |
| `windows-latest` | Same build and 9 suites | IDE and both samples for 20 seconds; staying alive at the timeout passes, a nonzero exit before it fails |
| `macos-latest` | Same build and 9 suites | IDE and both samples with a 20 second `gtimeout` window; timeout passes, a nonzero exit before it fails |

The workflow uses:

- .NET SDK `10.0.300`, the version pinned by `global.json`.
- `actions/checkout`, `actions/setup-dotnet` and `actions/cache`.
- `dotnet restore Fenix.slnx`, then `dotnet build Fenix.slnx -c Debug --no-restore`.
  `TreatWarningsAsErrors` comes from `Directory.Build.props`; CI does not
  override it.
- `dotnet run --project tests/Fenix.<Suite>.Tests --no-build -c Debug` for
  `Core`, `Layout`, `Dsl`, `Elmish`, `Controls`, `Designer`, `IDE`, `Platform`
  and `Ai`. Expecto suites are console apps, so `dotnet test` is never used.
- `fail-fast: false`, so one platform does not cancel the others.
- A concurrency group keyed on workflow and ref. Superseded pull request runs
  are cancelled; push runs are not.

The matrix validates `Fenix.slnx`, not `Fenix.Desktop.slnf`.

## Run the Linux smoke locally

Prerequisites: .NET SDK 10.0.300, SDL3, `xvfb`, `xauth` and the X11 libraries.
Ubuntu 24.04 does not package SDL3, so the workflow builds SDL3 3.4.18 from
source when `libsdl3-dev` is unavailable. On a system with SDL3 installed, no
extra setup is needed.

Build first, because the smoke uses `--no-build`:

```bash
dotnet build Fenix.slnx -c Debug

xvfb-run -a --server-args="-screen 0 1280x1024x24" \
  env SDL_VIDEODRIVER=x11 LIBGL_ALWAYS_SOFTWARE=1 \
  scripts/ci-smoke.sh \
    --timeout 45 \
    --pattern "First frame rendered successfully" \
    --log /tmp/fenix-ide.log \
    -- dotnet run --project src/Fenix.IDE --no-build -c Debug
```

Replace the command after `--` to smoke a sample:

```bash
dotnet run --project samples/Sample.Counter --no-build -c Debug
dotnet run --project samples/Sample.TaskTracker --no-build -c Debug
```

`scripts/ci-smoke.sh` options:

| Option | Meaning |
|---|---|
| `--timeout SECONDS` | Hard timeout, default 30; defaults are permissive enough for first-frame rendering |
| `--pattern REGEX` | Pattern the combined log must match, default `First frame rendered successfully` |
| `--log PATH` | Keep the combined stdout/stderr log at `PATH`; otherwise a temporary file is used and removed |
| `--` | Separates the script options from the command to run |

The script exits zero only when the command exits cleanly or reaches the
timeout and the log contains the pattern. A nonzero exit before the timeout,
a missing pattern or a missing dependency fails the step. On failure it prints
the last 120 log lines. On Linux, GNU `timeout` runs the command in its own
process group, so the SDL process is terminated with it.

The Windows and macOS smoke logic is inline in the workflow because their
timeout semantics differ. Windows uses `Start-Process` plus `taskkill /T`;
macOS uses `gtimeout` from Homebrew `coreutils`.

## Reading failures

1. Open the failed run under Actions, select the red job and the first red
   step. Each matrix leg is a separate job named after its runner.
2. Build failures: the compiler reports the warning as an error because
   `TreatWarningsAsErrors` is enabled. Reproduce with
   `dotnet build Fenix.slnx -c Debug`.
3. Test failures: the `Run test suites` step prints `==> Fenix.<Suite>.Tests`
   before each suite. Reproduce that suite with
   `dotnet run --project tests/Fenix.<Suite>.Tests` and filter with
   `-- --filter "<name>"` if needed.
4. Smoke failures: each smoke step prints the relevant log tail in the step
   output. During the run, logs are also written under `$RUNNER_TEMP`:
   `<name>.log` on Linux and macOS, and `<name>.out.log` plus `<name>.err.log`
   on Windows. Common causes are a missing SDL3 library, no X11 display, window
   creation failing on the host, or no first frame within the timeout.
5. Superseded pull request runs are cancelled by the concurrency group. Only
   the newest run for that ref is authoritative.

The workflow alone does not block merges. Once the repository has a remote,
`CI / <runner>` must be added as a required status check in branch protection
for failures to block merge.

## Cache strategy

- NuGet packages (`~/.nuget/packages`) and local .NET tools (`~/.dotnet/tools`)
  are cached per OS. The key hashes `global.json`, `Directory.Build.props`,
  `Directory.Packages.props`, `.config/dotnet-tools.json` and every `*.fsproj`,
  with a `${runner.os}-nuget-` restore prefix. Changing a package version or a
  project invalidates the exact key but can reuse the prefix.
- `bin/` and `obj/` are never cached. A stale build tree cannot mask a build
  failure.
- The Linux SDL3 source build is cached at `~/.local/sdl3` under
  `${runner.os}-sdl3-3.4.18`. The first cold run compiles SDL3; later runs
  reuse it until the pinned version changes.
- Caches are scoped per branch. Pull requests can restore the default branch
  prefix, so the first run on a new PR is usually warm.

## Known limitations

- No git remote exists, so the workflow has never been dispatched. The P7.T1
  acceptance criterion "all jobs green" remains open until the repository is
  pushed and the first matrix run is reviewed.
- Branch protection and required status checks are repository settings outside
  this workflow; they are not configured yet.
- Windows and macOS smoke only prove that the process starts and stays alive
  until the timeout. They do not assert the first-frame log line or inspect
  pixels, because the supported desktop path is currently Linux.
- The Windows and macOS jobs install the SDL3 runtime, but a backend gap on
  those platforms still surfaces as a red smoke step rather than a skipped
  step.
- GPU rendering, Vulkan/OpenGL presentation, mobile targets, packaging
  (P7.T2) and generated docs (P7.T7) are not covered. Performance budgets
  (P7.T4) run in the separate nightly `.github/workflows/benchmarks.yml`; see
  `docs/performance.md`.
- Screenshot and visual review remain manual; CI does not compare images or
  font rendering across platforms.
- The Linux job builds SDL3 3.4.18 from source on images without `libsdl3-dev`.
  A future runner image with the package available uses the distribution
  build instead; the two paths are not byte-identical.
