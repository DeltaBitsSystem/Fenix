# Ecosystem policy

> Status: living policy. Last updated: 2026-10-21.

Fenix integrates the .NET ecosystem instead of replacing it (vision pillar 5:
[curated ecosystem](../roadmap/vision.md#5-curated-ecosystem-not-a-reinvented-one)).
This document records the curated stack, where each package is allowed to live,
the gates a dependency must pass, and what Fenix deliberately does not build.
It does not define Fenix APIs; it says which third-party package to reach for
and how to keep it behind Fenix's own contracts.

Related documents:

- [P6 ecosystem plan](../roadmap/plan/06-ecosystem.md) — tasks and acceptance.
- [Async commands](async.md) — the supported HTTP and background-work pattern.
- [Continuous integration](ci.md) — how the stack is built and tested on Linux,
  Windows and macOS.
- [Directory.Packages.props](../Directory.Packages.props) — the central version
  list.
- [ADR-0001](../roadmap/decisions/architecture-decisions.md) — third-party code
  stays behind F#-facing abstractions.
- [ADR-0010](../roadmap/decisions/architecture-decisions.md) — package naming
  and the runtime dependency graph, owned by P6.T8.

## Status vocabulary

Every row in the curated table carries one status:

| Status | Meaning |
|---|---|
| `core` | Part of the Fenix stack: a package pinned in `Directory.Packages.props`, a BCL facility already used by Fenix code, or a pinned SDK, tool or system library the framework builds against. It may be a runtime, test or tooling dependency. |
| `sample` | Used only by a sample or template. It must not be referenced by `src/` and must not become a transitive dependency of a Fenix package. |
| `untested` | Recommended or under consideration, but no working sample or test in this repository exercises it yet. Treat it as a direction, not a guarantee. This describes the Fenix integration, not the package's maturity. |

A recommendation becomes `core` or `sample` only when a sample or test in this
repository exercises it. Otherwise it stays `untested` until P6.T2–P6.T6 or a
later task closes the gap.

## Current curated table

The table is the short list. The sections below explain the choices and the
exceptions.

| Package or tool | Area | Status | Why / notes |
|---|---|---|---|
| `Microsoft.Data.Sqlite` | Data | `untested` | Default local database driver: ADO.NET, no server, one file per app. Lands with `Sample.DataApp` in P6.T3. |
| `Dapper` | Data | `untested` | Use when hand-written SQL returns multi-column records and manual mapping dominates; not for schema or migrations. |
| `Npgsql` | Data | `untested` | PostgreSQL driver behind the same repository functions as SQLite; the server is external. |
| `Microsoft.Data.SqlClient` | Data | `untested` | SQL Server driver; documented path, local development in a container, no bundled server. |
| `DbUp` | Data | `untested` | Only when ordered scripts plus a migration ledger are worth a dependency; plain SQL is the default. |
| `EF Core` | Data | `untested` | Not a default: only for model-first apps that accept the abstraction, startup cost and migration tooling. |
| `Falco` | Web | `untested` | Default for `Sample.WebDesktop` in P6.T4: small F# DSL, minimal ceremony for a local companion server. |
| `Giraffe` | Web | `untested` | Choose when composing ASP.NET Core middleware and `HttpHandler`s, or when integrating existing Giraffe code. |
| `Saturn` | Web | `untested` | Choose for an opinionated MVC-style server application; more structure than a desktop companion server needs. |
| `System.Net.Http.HttpClient` | Web | `core` | BCL client. Use one long-lived instance and route calls through the `Cmd` async helpers; [Sample.Http](../samples/Sample.Http) proves the command pattern. |
| `FsHttp` | Web | `untested` | Scripting and test convenience only; not a core or production app dependency. |
| `System.Text.Json` | Serialization | `core` | BCL serializer; designer documents and command envelopes already use it. |
| `FSharp.SystemTextJson` | Serialization | `untested` | F# records, options and unions on top of `System.Text.Json`; adopt for app contracts in P6.T5. |
| `Thoth.Json` | Serialization | `untested` | Only for projects already standardized on it; never in Fenix core and not in new Fenix samples by default. |
| `Expecto` | Testing | `core` | Version 11.1.0 pinned; all nine suites are Expecto console apps run with `dotnet run`, never `dotnet test`. |
| `FsCheck` | Testing | `core` | Version 2.16.6 pinned; use for properties where an invariant is clearer than an example. |
| `Microsoft.Extensions.Logging.Abstractions` | Logging | `untested` | `ILogger` contracts for the P6.T6 adapter; `Fenix.Core.ILogSink` remains the app-facing seam. |
| `SkiaSharp` | Rendering | `core` | Version 4.148.0 pinned; only `Fenix.Render.Skia` references the package, and everything else uses `ICanvas`. |
| `SkiaSharp.NativeAssets.Linux` | Rendering | `core` | Version 4.148.0 pinned; Linux native assets. Windows and macOS asset packaging is P7 work. |
| `SDL3` | Platform | `core` | System library through the hand-written P/Invoke layer; no managed binding package (ADR-0002). |
| `FSharp.Core` | Runtime | `core` | Version 10.1.301 pinned centrally for every project. |
| `FSharp.Compiler.Service` | Tooling | `core` | Version 43.9.300 pinned; compiler integration lands in P4.T5. |
| `BenchmarkDotNet` | Tooling | `core` | Version 0.14.0 pinned for `Fenix.Benchmarks`. |
| `.NET SDK` | Packaging | `core` | Version 10.0.300 pinned by `global.json`; MSBuild and NuGet remain the build and package systems. |
| `NuGet` | Packaging | `core` | Only package source; versions are central in `Directory.Packages.props`, never in a project file. |
| `Fantomas` | Tooling | `core` | Version 6.0.4 local tool; formatting is required before commit. |
| `Vezel.Zig.Sdk` | Native tooling | `core` | Version 7.0.115 MSBuild SDK; builds the terminal PTY helper from Zig and ships no runtime package. Linux is validated; Windows/macOS are compile-verified. |

No row is `sample` yet. P6.T3 (SQLite), P6.T4 (web), P6.T5 (serialization and
configuration) and P6.T6 (logging) add the first sample-level integrations.

## Data

The default is SQLite through `Microsoft.Data.Sqlite`, with SQL kept in a small
repository module. A desktop app owns its data file; Fenix does not run a
database service. Connection strings come from configuration, never from source
control, and every statement is parameterized.

### Driver and mapping choice

| Situation | Choice |
|---|---|
| A few tables, explicit SQL, migrations and full control over the reader | Raw ADO.NET with the provider from the table above |
| Many queries returning records, hand-written SQL stays desirable, and mapping noise dominates | Dapper |
| Model-first domain with relationships, change tracking and provider-managed migrations are central | EF Core |
| An existing application already has a data layer | Keep it; isolate it behind the same repository functions |

Dapper earns its place when it removes repetitive `Read`/`GetOrdinal` mapping
without taking ownership of the schema. It does not justify itself for a couple
of queries, and it does not replace a migration tool. EF Core is a deliberate
exception, not the Fenix default: it brings a large abstraction, a model
lifecycle and its own migration format. Do not wrap EF Core in Fenix types or
expose `DbContext` from an application-facing module.

### Databases

- **SQLite**: `Microsoft.Data.Sqlite`, one file per app or workspace. Good for
  local tools, samples and single-user desktop applications. Back up by copying
  the file while the app is stopped, or through SQLite's backup facilities.
- **PostgreSQL**: `Npgsql`. Same repository seam as SQLite; the server is an
  external dependency the application configures.
- **SQL Server**: `Microsoft.Data.SqlClient`. The documented path is an existing
  instance or a local development container; `System.Data.SqlClient` is legacy
  and not the choice for new code.

P6.T3 owns the working sample, the exact configuration keys and the
provider-specific notes in the planned `docs/data.md`.

### Migrations

Plain, numbered SQL scripts are the default. Apply them at application start
for a single-user app, or through a small explicit command when the app can be
upgraded independently. Keep scripts idempotent where the provider allows it,
record the applied version, and never edit a script that has shipped.

Use `DbUp` when the migration ledger, ordering, embedded scripts and
transaction-per-script behavior are worth the dependency. Do not introduce a
second migration mechanism in the same application.

Fenix deliberately does not provide: an ORM, a migration engine, a schema
designer, generated repository code, a connection manager, offline
synchronization, or a bundled database. Those are application decisions or
ecosystem packages, not toolkit features.

## Web

A Fenix desktop app that needs a local API uses an ASP.NET Core server written
in F#. The desktop process and the server process are separate; the desktop app
talks to it over HTTP.

### Framework choice

- **Falco** is the default for `Sample.WebDesktop` in P6.T4. It has the smallest
  F# surface for a handful of JSON endpoints, which is what a desktop companion
  server usually needs.
- **Giraffe** is the choice when the server composes ASP.NET Core middleware and
  `HttpHandler`s, or when the application already uses Giraffe. It offers finer
  control than Falco at a slightly larger conceptual cost.
- **Saturn** is for a full server application with an opinionated
  controller/view structure. It is more framework than a desktop companion
  server needs.

All three are ASP.NET Core applications. Fenix does not add a routing layer, a
hosting abstraction or a web framework of its own.

Local-server conventions for samples:

- Bind to loopback (`127.0.0.1`), not all interfaces, unless the user explicitly
  configures remote access.
- Choose a port from configuration or bind an ephemeral port and pass the base
  URL to the desktop client. Do not hard-code a port shared by every app.
- Start and stop the server with the desktop app, and do not leave an orphan
  process after the window closes.
- Add authentication when the local API exposes sensitive data; loopback alone
  is not an authorization boundary on a multi-user machine.
- Keep CORS closed by default. A native HTTP client does not need a wildcard.

P6.T4 owns the working sample, the hosting and port rules, and the JSON contract
in the planned `docs/web.md`.

### HTTP clients

Use `System.Net.Http.HttpClient` from the BCL. Keep one long-lived client per
base address rather than creating one per request, set a timeout, and pass a
`CancellationToken` through every call.

Run requests from `Cmd`, not from `view`:

- `Cmd.ofAsync` or `Cmd.ofTask` for a single request.
- `Cmd.ofAsyncKeyed` or `Cmd.ofTaskKeyed` when a newer request should cancel the
  previous one, such as search-as-you-type.
- `Cmd.cancelKey` and `Cmd.cancelAll` for explicit cancellation and shutdown.

Results are dispatched through `IDispatcher`; failures are modelled as `Result`
data, not thrown into `update`. See [Async commands](async.md) for the API,
dispatcher wiring, cancellation and the replacement for `Task.Run` in views.
[Sample.Http](../samples/Sample.Http) is the runnable reference.

`FsHttp` is a scripting and test convenience. It is not a core dependency, and
production app code uses `HttpClient` through the `Cmd` helpers so cancellation
and dispatcher delivery stay consistent.

## Serialization

`System.Text.Json` is the serializer. F# types use `FSharp.SystemTextJson` so
records, options and discriminated unions round-trip without hand-written
converters. P6.T5 adopts it in samples and documents configuration precedence.

Rules:

- Keep one shared options value per application (naming policy, converters,
  number handling) and use it for HTTP contracts and configuration.
- Prefer explicit DTO records at process and HTTP boundaries. Do not serialize
  designer internals, controls or live application state.
- The designer document is its own versioned JSON format. Keep its DTOs and
  options separate from application contracts; do not change its format as a
  side effect of an app serialization choice.
- `Thoth.Json` is allowed only when a project already standardizes on it. It is
  not added to Fenix core and not chosen for new Fenix samples: a second
  serializer increases inconsistency, and Fenix is not a Fable target where
  Thoth's portability would justify it.
- Do not hand-roll JSON. Do not add another JSON library to core.

## Testing

Expecto is the test framework; FsCheck covers properties. Every test project is
a console application with `[<EntryPoint>]`, so run it with `dotnet run`:

```bash
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Layout.Tests -- --filter "Align.Stretch"
```

`dotnet test` does not discover Expecto suites and silently reports success with
zero tests. Never use it. This applies to local runs and CI; see
[Continuous integration](ci.md). HTTP integration tests use a local
`HttpListener` or the `FakeServer` pattern from `Fenix.Ai.Tests`, never the
public network.

Use FsCheck for invariants (for example layout arithmetic), and Expecto example
tests for named behavior and regressions. A recommendation in this document
needs a test or sample here before it is described as supported.

## Logging

`Fenix.Core.ILogSink` and `Fenix.Core.Logger` are the application-facing logging
contract. An app installs a sink once at startup with `Logger.setSink`; Fenix
code logs through `Logger` and never depends on a third-party logging package.

`Microsoft.Extensions.Logging` is the interop direction for server and host
code. P6.T6 adds the adapter, in this order:

1. **MEL to Fenix**: an `ILoggerProvider`/`ILogger` implementation forwards
   entries to a Fenix `ILogSink`, mapping levels and using the MEL category as
   the Fenix area or a property. This lets ASP.NET Core and shared libraries log
   into the same sink as the desktop app.
2. **Fenix to MEL**: a Fenix `ILogSink` that writes through an MEL `ILogger` or
   provider, for hosts that already own the logging pipeline.

The adapter lives outside `Fenix.Core`; `Microsoft.Extensions.Logging`
abstractions must not appear in Fenix public APIs. `ILogSink` is a seam, not a
replacement logging framework: it does not provide providers, filters,
structured sinks, rotation or export. Sinks must not block the UI thread, and
logging stays local by default (ADR-0011). P6.T6 owns the package placement and
the reverse-provider guidance.

## Packaging and tooling

- **SDK and target**: .NET SDK 10.0.300, pinned by `global.json` with
  `rollForward: latestMinor`; `net10.0` for every project.
- **Packages and build**: NuGet and MSBuild through the `dotnet` CLI. Versions
  are central in `Directory.Packages.props`; project files use versionless
  `PackageReference` items. Floating versions are not allowed.
- **Formatting**: Fantomas 6.0.4 as a local tool, restored with
  `dotnet tool restore` and run with `dotnet fantomas`. `TreatWarningsAsErrors`
  is enabled, so formatting and warnings are part of the build gate.
- **Templates**: P6.T2 generates projects with `dotnet new`; templates reference
  published Fenix packages (or a local feed until P7.T2), never a checkout path.
- **No JavaScript toolchain**: no Node, npm, bundler, transpiler or CSS build
  step. Fenix UI is F#; samples and templates must build with the .NET SDK
  alone.
- **Native assets**: a dependency with native code must document its supported
  RIDs and its missing-native behavior. SkiaSharp supplies Linux assets
  explicitly; SDL3 is a system library on Linux (ADR-0002), and per-RID native
  packaging is P7 work.
- **AOT and trimming**: Fenix does not currently guarantee trimmed or
  AOT-published apps. Assess every dependency for reflection use, prefer
  source-generated or annotation-friendly paths, and require a publish smoke on
  each claimed platform before describing AOT or trimming as supported.
- **Size**: measure the added publish size. Prefer the BCL or an existing
  dependency over a new package for a small convenience.

## Dependency policy

A package enters the stack only after these gates pass. Record the evidence in
the review or the ADR; do not rely on reputation alone.

| Gate | Pass condition |
|---|---|
| License | Compatible with Fenix's MIT distribution. MIT, BSD and Apache-2.0 are acceptable; GPL and AGPL are not shipped in the Fenix stack; any other license needs explicit review and, if required, notices. |
| Maintenance | A release or maintained branch within the last 12 months, support for `net10.0`, and a plausible security-response path. An unmaintained package needs a documented fork or replacement plan. |
| Native assets | Linux, Windows and macOS assets are available, or the system dependency is documented; no runtime download of native binaries; missing-library behavior is clear. |
| AOT and trimming | Reflection in the used code paths is understood and annotated or avoided. A trimmed/AOT claim requires a publish smoke on the claimed platform. |
| Package size | The capability justifies the added publish size and transitive graph; a BCL or existing package alternative was considered. |
| Security posture | No known unpatched critical or high advisory, a small transitive graph, pinned versions, and a NuGet vulnerability audit during review. |
| Evidence | A working sample or test in this repository exercises the package. Otherwise the table row is marked `untested` and the package is not described as a default. |

### Approval path

- **Core dependency**: referenced by `src/`, shipped in a Fenix package, or
  replaces a pinned tool. Requires an ADR in
  [`roadmap/decisions/architecture-decisions.md`](../roadmap/decisions/architecture-decisions.md)
  covering context, decision, alternatives and consequences, plus a row in the
  curated table, a central version, tests and updated docs. ADR-0010 must be
  updated when the package changes the published dependency graph or names.
- **Sample-only dependency**: used only by a sample or template. No ADR is
  required, but it needs a table row, a central `PackageVersion`, a working
  sample, and no reference from `src/`. It must stay out of the Fenix core
  package graph; promoting it later follows the core path.
- **Untested candidate**: a table row and a short note on what would prove it.
  It must not be referenced by `src/` and must not be presented as supported.
- **Removal**: supersede the ADR when one exists, remove the central version once
  no project references the package, and update the table in the same change.

### Security and supply chain

Use the smallest dependency that solves the problem, keep the transitive graph
visible, and run a vulnerability audit before adding or upgrading a package:

```bash
dotnet list package --vulnerable --include-transitive
```

Do not add packages that download or execute code at runtime, and do not add a
package solely to avoid a few lines of F#. Report vulnerabilities through
`SECURITY.md` once P6.T9 lands, not in a public issue.

## How to add a package

- [ ] Confirm the BCL or an existing Fenix facility does not already cover the
      need. Check the curated table and `Directory.Packages.props`.
- [ ] Classify the dependency as `core` or `sample`. A core dependency needs an
      ADR before the first reference.
- [ ] Evaluate every gate above and record the evidence: license, last release,
      target framework, RID support, trimming/AOT behavior, size and audit.
- [ ] Add a `PackageVersion` to `Directory.Packages.props`. Reference it without
      a version from the project that needs it.
- [ ] Keep the package behind an F# seam. Do not expose third-party types from
      Fenix public APIs (ADR-0001). A sample may use the package directly at its
      own boundary.
- [ ] Add a sample or test that exercises the package. If that is not possible,
      mark the table row `untested` and do not call it a default.
- [ ] Update the curated table and, for a core dependency, the ADR. Update
      `docs/` and the sample index when behavior or commands change.
- [ ] Run restore, build, the affected Expecto suites and Fantomas. Never use
      `dotnet test`.

## Non-goals

- **No ORM or migration framework owned by Fenix.** SQLite, Npgsql, SQL Server,
  Dapper, EF Core and DbUp are integrations. Fenix does not add a query DSL,
  entity tracker, schema migration engine or schema designer.
- **No web framework.** Desktop-plus-server samples use ASP.NET Core through
  Falco, Giraffe or Saturn. Fenix does not add routing, hosting or HTTP
  abstractions of its own.
- **No separate JSON library in core.** `System.Text.Json` is the BCL choice
  and `FSharp.SystemTextJson` is the F# adapter. `Thoth.Json` is not a core
  dependency or a new-sample default.
- **No logging framework replacement.** `ILogSink` is a seam for Fenix and
  application code; apps keep their chosen logging stack. Fenix does not provide
  providers, sinks, rotation, storage or export.
- **No JavaScript or Node toolchain.** No npm, bundler, transpiler, CSS pipeline
  or WebView-based UI in the build or the stack.
- **No bundled database.** SQLite is a file the app owns; PostgreSQL and SQL
  Server are external services. Fenix does not ship a database server.
- **No package manager, build system, compiler, rasterizer or window system.**
  NuGet, MSBuild, FSharp.Compiler.Service, SkiaSharp and SDL3 remain the
  ecosystem choices (vision pillar 5).
- **No telemetry by default.** Logging and diagnostics stay local unless the
  user configures an external destination (ADR-0011).

## Open adoption items

The recommendations above become supported as these tasks land:

| Task | What it proves |
|---|---|
| P6.T2 | Templates build and run against Fenix packages without a checkout reference. |
| P6.T3 | `Sample.DataApp` exercises SQLite CRUD, repository boundaries, configuration and migrations; `docs/data.md` documents PostgreSQL and SQL Server. |
| P6.T4 | `Sample.WebDesktop` exercises a Falco (or Giraffe) local server and the `HttpClient`/`Cmd` client path. |
| P6.T5 | `FSharp.SystemTextJson` handles app contracts; configuration precedence is documented; the designer format stays separate. |
| P6.T6 | The `Microsoft.Extensions.Logging` adapter shares one log story with `Fenix.Core.ILogSink`. |
| P6.T8 | ADR-0010 fixes package names and the runtime dependency graph. |

Until then, the data, web, serialization and logging rows above remain
`untested` and must not be presented as Fenix-supported defaults.
