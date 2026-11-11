# P6 — Ecosystem

> Status: planned. Depends on: P0. May run in slices any time.

## Goal

Fenix users get a complete, curated stack for the app scenarios F# developers
actually build — desktop apps with data, desktop apps talking to services,
packaged libraries — by integrating the best of the .NET ecosystem instead of
reinventing it (vision pillar 5).

## Exit criteria

- [ ] `dotnet new` templates generate buildable desktop apps (plain, designer,
      data-backed) against Fenix packages.
- [ ] Data guidance and a working SQLite sample; documented PostgreSQL and SQL
      Server paths.
- [ ] Desktop-plus-web sample: a Fenix app talking to a local F# web server
      (Falco or Giraffe), documented.
- [ ] JSON, logging and HTTP conventions documented with working examples.
- [x] Dependency policy documented: how a third-party library enters the stack.
      (2026-11-11: `docs/dependency-policy.md`, with `docs/ecosystem.md` as the curated table.)
- [x] Community baseline: issue templates, security policy, contribution guide
      updated. (2026-11-11: CONTRIBUTING, SECURITY, issue forms and the PR template
      refreshed; the repository has no remote, so the Security tab and advisory links are unverified.)

## Tasks

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P6.T1 | Ecosystem policy | `docs/ecosystem.md`: the curated table from the vision with concrete package choices (SQLite, Npgsql, Dapper/EF Core guidance, Falco/Giraffe/Saturn, System.Text.Json + FSharp.SystemTextJson, Expecto, FsHttp/HttpClient), rules for adding a dependency (license, maintenance, native assets, AOT), and explicit non-goals. Done 2026-10-21: `docs/ecosystem.md` records the curated table with `core`/`sample`/`untested` status, data/web/serialization/testing/logging/tooling guidance, dependency gates and approval path, a package checklist, and non-goals; P6.T2–P6.T6 carry the `untested` integrations to samples. | S |
| P6.T2 | Template pack | `Fenix.Templates`: `fenix-desktop` (plain app), `fenix-designer-app` (design document + generated view), `fenix-library`, `fenix-data` (SQLite). Templates reference Fenix packages once P7.T2 publishes them (use a local feed until then). Acceptance: template smoke test builds and runs headlessly | M |
| P6.T3 | Data integration | `Sample.DataApp`: SQLite CRUD behind a small repository module using `Microsoft.Data.Sqlite` (or Dapper where it earns its place), wired to a designer-built UI; `docs/data.md` covering migrations (plain SQL or DbUp), PostgreSQL via Npgsql, connection configuration, and what Fenix deliberately does not provide | M |
| P6.T4 | Web integration | `Sample.WebDesktop`: minimal Falco (or Giraffe) server plus a Fenix desktop client consuming it through HTTP; `docs/web.md` documenting hosting, ports, JSON contracts, and when to choose each framework | M |
| P6.T5 | Serialization and configuration | Adopt `FSharp.SystemTextJson` in samples for F# types; configuration through JSON files with a documented precedence (defaults, user, workspace); keep design documents on their own versioned format | S |
| P6.T6 | Logging bridge | Adapter from `Microsoft.Extensions.Logging` to `Fenix.Core.ILogSink` (and guidance for the reverse through a provider) so server code and Fenix code share one log story | S |
| [x] P6.T7 | Async commands and HTTP | `Cmd` helpers for cancellable async work (HTTP sample included) with UI-thread dispatch through `IDispatcher`; document the pattern replacing ad-hoc `Task.Run` in views. Done 2026-10-21: `Cmd.ofAsync`, `Cmd.ofTask`, `Cmd.ofAsyncKeyed`, `Cmd.ofTaskKeyed`, `Cmd.cancelKey`, `Cmd.cancelAll` and `CancellationRegistry`; keyed work cancels the previous request and suppresses stale dispatches; failures are logged without escaping. `Sample.Http` fetches a URL with cancellable `HttpClient` work and a Stop button; `docs/async.md` documents the dispatcher wiring and the replacement for `Task.Run` in views. 6 new Elmish tests. | M |
| [x] P6.T8 | Package naming ADR | Decide the published package names and the runtime dependency graph; record in ADR-0010. Acceptance: ADR merged before P7.T2. Done 2026-10-21: ADR-0010 accepted with the `Fenix.*` naming rule, the acyclic package graph (Core through Elmish/Designer/Ai and the Skia/SDL/Headless backends), the `Fenix` and `Fenix.Desktop` meta-packages, the rule that `Fenix.IDE` ships as an app rather than a NuGet dependency, lockstep 0.x versions, native assets owned by backend packages, and the clean-directory acceptance criterion for P7.T3. | S |
| [x] P6.T9 | Community baseline | Issue templates (bug, feature), `SECURITY.md`, PR checklist aligned with `AGENTS.md`; label guidance for roadmap-phase work. Done 2026-10-21: GitHub issue forms for bugs and features (with `needs-triage` and a private-security contact link), `SECURITY.md` with supported versions, private reporting, response targets and token-handling scope, a PR template mirroring the AGENTS.md architecture/test/format gates, `docs/labels.md` for type/area/phase/size/state labels and roadmap task titles, and a CONTRIBUTING refresh covering all nine suites, roadmap task commits, AI-assisted contributions and private security reporting. | S |
| [x] P6.T10 | Samples gallery | Index of every sample with a screenshot, one-paragraph description and exact run command in `docs/samples.md`. Done 2026-10-21: `docs/samples.md` indexes all six samples with run commands, descriptions and window screenshots (HelloWorld and Http captured fresh; Counter, TodoApp and TaskTracker reused; Dashboard documents its console output), links each sample to the feature it exercises, and states the packaging acceptance rule for P7.T3. README links the gallery. | S |

## Notes

- Templates and samples are also the acceptance tests for packaging: if a
  template needs a project reference to the checkout, packaging is not done.
- Every recommendation in `docs/ecosystem.md` must have a working sample or an
  explicit `untested` marker.

## Verification

```bash
dotnet build Fenix.slnx -c Debug
dotnet new install Fenix.Templates
dotnet new fenix-data -o /tmp/FenixDataSmoke
dotnet build /tmp/FenixDataSmoke
dotnet run --project samples/Sample.DataApp -- --smoke
```
