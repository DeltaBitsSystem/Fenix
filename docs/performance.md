# Performance budgets

Fenix tracks the cost of the layout and paint pipeline with BenchmarkDotNet.
The suite, the checked-in budgets and the report tool live in
`benchmarks/Fenix.Benchmarks`; `.github/workflows/benchmarks.yml` runs them
nightly and on demand.

Status: the suite, budgets and report tool were verified locally on
2026-10-25. The workflow is authored but **has not run in CI**: this checkout
has no git remote, so the first scheduled or dispatched run is still pending.
See [Known limitations](#known-limitations).

## What is measured

All benchmark classes use `[<MemoryDiagnoser>]`. Every result therefore carries
mean time, allocated bytes per operation and Gen0/Gen1/Gen2 collection counts.
The checked report always prints all three GC columns, including the ones
BenchmarkDotNet would otherwise hide when they are zero.

| Category | Benchmark | What it covers |
|---|---|---|
| `DSL` | `LayoutBench.BuildTree`, `BuildTree10x` | Building the counter `Element` tree, including the 10x variant for allocation noise |
| `ToLayout` | `LayoutBench.ToLayout_Simple` | Converting the `Element` tree to a `LayoutNode` tree with the fake text measurer |
| `LayoutCompute` | `LayoutBench.LayoutCompute_Simple` | Measure and arrange a prebuilt `LayoutNode` at 800x600 |
| `LayoutCompute` | `LayoutBench.LayoutCompute_Complete` | `ToLayout` plus layout in one operation |
| `HitTest` | `LayoutBench.HitTest_Hit`, `HitTest_Miss` | Layout followed by `HitTest.findTarget` at a hit and a miss point |
| `Paint` | `LayoutBench.Paint_Full` | Layout followed by `Paint.paint` into a recording-free `ICanvas` fake |
| `Frame` | `PipelineBench.Pipeline_Full(Count=0,1,100,999)` | A complete frame: build the tree, `ToLayout`, layout, paint |
| `Frame` | `PipelineBench.Pipeline_LayoutOnly`, `Pipeline_DSLBuildOnly`, `Pipeline_ToLayoutOnly` | Frame sub-stages at the same counter values |

`Pipeline_Full` is the frame-allocation benchmark: its allocated bytes per
operation is the per-frame allocation cost of the toolkit path without the GPU
presenter. The `Count` parameters exercise counter values with different text
lengths, so the measured cost includes text-dependent layout and paint work.

The font benchmarks in `FontBenchmarks.fs` still exist for manual investigation
of native text measurement, but they are not part of the budgeted category set
and the CI job does not run them. Native text shaping is listed under
[known exclusions](#known-exclusions).

## Budget file

`benchmarks/Fenix.Benchmarks/budgets.json` is the single source of truth. It has
one entry per measured benchmark and parameter combination:

```json
{
  "benchmark": "PipelineBench.Pipeline_Full",
  "parameters": "Count=999",
  "category": "Frame",
  "baselineMeanMicroseconds": 6.663,
  "meanMicroseconds": 8.995,
  "baselineAllocatedBytes": 26344,
  "allocatedBytes": 30296
}
```

- `baseline*` records the calibration measurement.
- `meanMicroseconds` and `allocatedBytes` are the enforced budget values. They
  already include the calibration margin: **+35% for time** and **+15% for
  allocated bytes**.
- The `thresholds` block repeats those margins for report messages and human
  review. The gate compares the measured value with the enforced budget, so a
  regression beyond the threshold fails the job.

### Checked-in budgets

| Benchmark | Category | Baseline mean (us) | Budget mean (us) | Baseline allocated (B) | Budget allocated (B) |
|---|---|---:|---:|---:|---:|
| `LayoutBench.BuildTree` | DSL | 2.590 | 3.497 | 15656 | 18005 |
| `LayoutBench.BuildTree10x` | DSL | 27.833 | 37.575 | 156560 | 180044 |
| `LayoutBench.ToLayout_Simple` | ToLayout | 0.432 | 0.584 | 2152 | 2475 |
| `LayoutBench.LayoutCompute_Complete` | LayoutCompute | 2.489 | 3.361 | 7424 | 8538 |
| `LayoutBench.LayoutCompute_Simple` | LayoutCompute | 1.280 | 1.728 | 3824 | 4398 |
| `LayoutBench.HitTest_Hit` | HitTest | 1.536 | 2.074 | 4496 | 5171 |
| `LayoutBench.HitTest_Miss` | HitTest | 1.501 | 2.026 | 4496 | 5171 |
| `LayoutBench.Paint_Full` | Paint | 2.101 | 2.836 | 7056 | 8115 |
| `PipelineBench.Pipeline_DSLBuildOnly(Count=0)` | Frame | 2.746 | 3.707 | 15656 | 18005 |
| `PipelineBench.Pipeline_DSLBuildOnly(Count=1)` | Frame | 2.678 | 3.616 | 15656 | 18005 |
| `PipelineBench.Pipeline_DSLBuildOnly(Count=100)` | Frame | 2.676 | 3.612 | 15656 | 18005 |
| `PipelineBench.Pipeline_DSLBuildOnly(Count=999)` | Frame | 2.651 | 3.579 | 15688 | 18042 |
| `PipelineBench.Pipeline_Full(Count=0)` | Frame | 6.130 | 8.276 | 26312 | 30259 |
| `PipelineBench.Pipeline_Full(Count=1)` | Frame | 6.285 | 8.485 | 26312 | 30259 |
| `PipelineBench.Pipeline_Full(Count=100)` | Frame | 6.442 | 8.696 | 26312 | 30259 |
| `PipelineBench.Pipeline_Full(Count=999)` | Frame | 6.663 | 8.995 | 26344 | 30296 |
| `PipelineBench.Pipeline_LayoutOnly(Count=0)` | Frame | 5.265 | 7.107 | 23080 | 26542 |
| `PipelineBench.Pipeline_LayoutOnly(Count=1)` | Frame | 5.386 | 7.271 | 23080 | 26542 |
| `PipelineBench.Pipeline_LayoutOnly(Count=100)` | Frame | 5.775 | 7.796 | 23080 | 26542 |
| `PipelineBench.Pipeline_LayoutOnly(Count=999)` | Frame | 5.347 | 7.219 | 23112 | 26579 |
| `PipelineBench.Pipeline_ToLayoutOnly(Count=0)` | Frame | 3.181 | 4.295 | 17808 | 20480 |
| `PipelineBench.Pipeline_ToLayoutOnly(Count=1)` | Frame | 3.219 | 4.346 | 17808 | 20480 |
| `PipelineBench.Pipeline_ToLayoutOnly(Count=100)` | Frame | 3.200 | 4.320 | 17808 | 20480 |
| `PipelineBench.Pipeline_ToLayoutOnly(Count=999)` | Frame | 3.237 | 4.370 | 17840 | 20516 |

## Calibration

The checked-in budgets were calibrated with a Release run on a quiet local
machine, using the `ShortRun` job already configured in `Program.fs` (3 warmup
iterations, 5 actual iterations, 1 launch):

```bash
dotnet build benchmarks/Fenix.Benchmarks/Fenix.Benchmarks.fsproj -c Release
dotnet run --project benchmarks/Fenix.Benchmarks -c Release --no-build -- \
  --artifacts /tmp/opencode/fenix-bench-calibration \
  --anyCategories DSL ToLayout LayoutCompute HitTest Paint Frame
```

The run used .NET SDK 10.0.302 on Linux, AMD Ryzen 5 5600X, with the repository
at the commit that introduced this file. Every budget was set from that run's
mean and allocated bytes, then rounded up after applying the margins. No budget
is an invented target.

`ShortRun` is deliberately short enough for CI. It is not a precision
statistics job: the margins absorb run-to-run noise. A result close to its
budget should be re-run before it is treated as a real regression.

## Run locally

Run the full budgeted suite from the repository root:

```bash
dotnet build benchmarks/Fenix.Benchmarks/Fenix.Benchmarks.fsproj -c Release
dotnet run --project benchmarks/Fenix.Benchmarks -c Release --no-build -- \
  --artifacts BenchmarkDotNet.Artifacts \
  --anyCategories DSL ToLayout LayoutCompute HitTest Paint Frame
```

Then check the budgets:

```bash
dotnet run --project benchmarks/Fenix.Benchmarks -c Release --no-build -- \
  --report BenchmarkDotNet.Artifacts \
  --budgets benchmarks/Fenix.Benchmarks/budgets.json \
  --output benchmark-report \
  --require-all
```

`--require-all` makes the check fail when a budget has no matching result. Use
it for a full local run and in CI; omit it for a reduced smoke run.

A reduced smoke run is useful while iterating:

```bash
dotnet run --project benchmarks/Fenix.Benchmarks -c Release --no-build -- \
  --artifacts /tmp/fenix-bench-smoke \
  --anyCategories Paint

dotnet run --project benchmarks/Fenix.Benchmarks -c Release --no-build -- \
  --report /tmp/fenix-bench-smoke \
  --output /tmp/fenix-bench-smoke-report
```

The second command still fails on a measured benchmark with no budget or on a
regression, but it tolerates budgets whose benchmarks were not part of the
filtered run.

### Report tool options

| Option | Meaning |
|---|---|
| `--report <dir>` | Required for report mode; BenchmarkDotNet artifacts directory to read |
| `--budgets <path>` | Budget JSON; defaults to `benchmarks/Fenix.Benchmarks/budgets.json`, then `budgets.json` next to the executable |
| `--output <dir>` | Report directory, default `benchmark-report` |
| `--require-all` | Fail when a budget entry has no result |
| `--report=<dir>`, `--budgets=<path>`, `--output=<dir>` | Same options in `key=value` form |

Without `--report`, all arguments go to BenchmarkDotNet, so filters, category
selection and `--artifacts` work as usual (`--anyCategories`, `--filter`,
`--job`, and so on).

The tool reads the `*-report-full.json` files written by `JsonExporter.Full`,
writes:

- `benchmark-report.md`: human-readable table and failure details;
- `benchmark-report.json`: machine-readable summary, measured values, budgets,
  allocation and GC figures, and failures.

It exits `0` when every measured benchmark is within budget, `1` on a
regression or missing budget, and `2` when the report cannot be produced.

## Reading a failure

The CI job prints the Markdown report to the step summary and uploads it as the
`benchmark-budget-report` artifact. A failing entry looks like this:

```text
- `PipelineBench.Pipeline_Full(Count=999)`: mean 12.410 us exceeds budget 8.995 us
  (measured 38.0% over budget, budget = baseline 6.663 us + 35.0% time threshold);
  allocated 40200 B exceeds budget 30296 B
  (measured 32.7% over budget, budget = baseline 26344 B + 15.0% allocation threshold).
```

The line names the benchmark and its parameters, the measured value, the
enforced budget and the calibration threshold. To reproduce:

1. Download `benchmark-budget-report` from the failed run and open
   `benchmark-report/benchmark-report.md`.
2. Run the reported benchmark alone on a quiet machine:
   `dotnet run --project benchmarks/Fenix.Benchmarks -c Release -- --filter '*Pipeline_Full*' --artifacts /tmp/repro`
3. Check the report with the same `--budgets` file.
4. If the regression is real, fix it. Common causes are accidental allocations
   in a hot path, a newly added layout node per frame, or a changed text
   measurement path. See `AGENTS.md` for the allocation rules.
5. If the result was noise, re-run the full suite. Do not raise a budget to make
   a single noisy run pass.

Timing is sensitive to CPU frequency, thermal state and concurrent load. The
CI runner is not the calibration machine, which is why the time margin is 35%
rather than the 15% used for allocations. During local verification a
`Paint_Full` smoke run measured 2.81 us, above the first calibrated budget;
three immediate re-runs measured 2.15-2.18 us. The wider margin keeps one noisy
run from looking like a regression while still catching sustained drift.
Allocation bytes are much more stable and should normally be treated as a hard
signal.

## Updating budgets intentionally

Budgets may change when a deliberate performance trade-off or a real
improvement lands. The rule is two reviewers and a recorded decision:

1. Run the full Release suite on a quiet machine and save the artifacts.
2. Open `benchmark-report.md` and confirm that no failing entry is a real
   regression that should be fixed instead.
3. Recompute each budget from the new baseline: multiply mean microseconds by
   `1.35` and allocated bytes by `1.15`. Update `baseline*`,
   `meanMicroseconds`, `allocatedBytes`, `calibration.at`, `calibration.command`
   and `calibration.machine` in `budgets.json`.
4. Open a pull request that contains only the budget change plus a short
   explanation. It needs approval from one performance owner and one other
   maintainer.
5. Record the reason in the architecture decision log
   (`roadmap/decisions/architecture-decisions.md`) when the change accepts a
   lasting regression rather than tracking an improvement.
6. The same commit must pass the benchmark gate before merge.

Never edit a budget to match a single red run, and never lower a budget only
because the machine happened to be faster that day. Improvements can lower
budgets, but they still follow the two-reviewer rule.

## CI workflow

`.github/workflows/benchmarks.yml` runs:

- on a nightly schedule (`04:00 UTC`) and on `workflow_dispatch`;
- on `ubuntu-latest`, with a 90-minute job timeout and a 60-minute shell timeout
  around the benchmark suite;
- a Release restore and build of `benchmarks/Fenix.Benchmarks`;
- the budgeted categories `DSL`, `ToLayout`, `LayoutCompute`, `HitTest`, `Paint`
  and `Frame`;
- the report tool with `--require-all`;
- an upload of `benchmark-artifacts` and `benchmark-report` as the
  `benchmark-budget-report` artifact, even when a step fails;
- the Markdown report in the job summary;
- a final gate that fails the job if either the benchmark suite or the budget
  check failed.

The manual dispatch input `categories` accepts a space-separated category list
for a reduced run. Leave it empty to run the full budgeted suite and enforce
`--require-all`.

The workflow is intentionally separate from `ci.yml`: a nightly benchmark job
is too slow and too noisy for the per-push test matrix.

## Known exclusions

- **GPU and presentation**: benchmarks stop at `ICanvas`. They do not measure
  Skia GPU submission, swap chains, vsync or window presentation.
- **Native text shaping**: `ToLayout` and `Paint` use a fake text measurer. The
  `FontBench` class measures native Skia font creation and measurement
  manually, but it is not in the budget gate.
- **Startup, JIT and trimming**: the suite measures steady-state operations, not
  application start, first-frame compilation or NativeAOT size.
- **Working set and long-run leaks**: allocated bytes per operation is measured;
  process working set, heap growth over hours and handle leaks are left to
  `P7.T10`.
- **Cross-platform variance**: CI runs the budget gate only on Ubuntu. Windows
  and macOS runners have different CPUs and clocks, so a single budget set
  cannot enforce both fairly.
- **Statistical regression detection**: the gate uses a fixed budget and exits
  nonzero on any exceedance. It is not a benchmark-to-benchmark statistical
  comparison against a previous commit.
- **CI execution**: the repository has no remote, so this workflow has never
  been dispatched. The acceptance criterion "budget report in CI artifacts"
  remains pending until the first run is reviewed.
