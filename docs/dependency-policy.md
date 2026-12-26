# Dependency policy

> Status: living policy. Last updated: 2026-11-11.

This document describes how a third-party library enters the Fenix stack. The
curated package list, its status values and the per-package rationale are in
[docs/ecosystem.md](ecosystem.md). The package naming and dependency graph are
in ADR-0010.

## 1. Check whether the stack already covers the need

Use the BCL, an existing Fenix facility or a package already in
`Directory.Packages.props` first. Do not add a package to save a few lines of
F#.

## 2. Pass the gates

A package enters only after it passes every gate in
[docs/ecosystem.md](ecosystem.md#dependency-policy). In summary:

- **License**: MIT, BSD and Apache-2.0 are accepted. GPL and AGPL are not
  shipped in the Fenix stack. Any other license needs explicit review and a
  notice in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md).
- **Maintenance and target**: a release within the last 12 months and support
  for `net10.0`.
- **Security**: no known unpatched high or critical advisory, and a small
  transitive graph. Run `dotnet list package --vulnerable --include-transitive`.
- **Evidence**: a sample or test in this repository must exercise the package.
  Otherwise the package is recorded as `untested` and is not described as a
  default.

Record the evidence in the ADR or the pull request.

## 3. Choose the layer

Third-party code stays behind a Fenix seam (ADR-0001). Place the reference at
the lowest layer that needs it:

- `Fenix.Core` has no third-party dependencies beyond FSharp.Core.
- Third-party types never appear in a public API of a Fenix package.
- Only backend projects reference a graphics or platform library. The
  native WebGPU API is restricted to `Fenix.Gpu`. `scripts/gates.sh` enforces
  this with a grep over `src/`, `tests/`, `samples/`, `engine/` and `tools/`.
- Controls, DSL and Elmish code never reference a backend library.
- Samples and templates may use a package at their own boundary. They must not
  be referenced from `src/`.
- Test-only and benchmark-only packages are referenced only from their test or
  benchmark project.

## 4. Pin the version centrally

- Add a `PackageVersion` to `Directory.Packages.props`. Project files use
  versionless `PackageReference` items.
- Floating versions (`*` or ranges) are not allowed.
- Do not add a package to a project file without a central version.

## 5. Handle native assets per runtime identifier

A package with native code must document its supported RIDs and its behavior
when the native library is missing.

- Native binaries come from NuGet packages, except wgpu-native, which the build
  takes from its own release at a pinned version and checksum (ADR-0029). Fenix
  does not download native code at runtime.
- The package that owns a native dependency ships its assets. Fenix packages do
  not duplicate native binaries. The meta-package `Fenix.Desktop` must not add
  assets of its own (ADR-0010).
- Current native assets:
  - WebGPU: wgpu-native, pinned in `native/webgpu/runtimes.props` and packed by
    `Fenix.Gpu`.
  - FreeType: `AlvorKit.FreeType.Native`, with per-RID assets.
  - SDL3: the native files of `ppy.SDL3-CS`, called through Fenix's own P/Invoke
    layer (ADR-0002).
- Windows and macOS asset coverage is tracked as P7 and P8 work. Do not claim a
  platform as validated until it has been run (see
  [docs/platforms.md](platforms.md)).

## 6. Check AOT, trimming and size

- Reflection in the code paths Fenix uses must be understood and either
  avoided or annotated.
- A trimmed or AOT claim requires a publish smoke test on each platform that
  is claimed.
- Measure the added publish size. Prefer the BCL or an existing dependency for
  small conveniences.

## 7. Approval and records

- **Core dependency** (referenced by `src/` or shipped in a package, or
  replacing a pinned tool): needs an ADR with context, decision, alternatives
  and consequences, a row in the curated table, a central version, tests and
  updated docs. A change to the package graph also requires an ADR-0010
  amendment.
- **Sample-only dependency**: needs a table row, a central version and a working
  sample. It must not be referenced from `src/`.
- **Untested candidate**: a table row and a note on what would prove it. It is
  not referenced from `src/`.
- **Upgrades and removals**: update `Directory.Packages.props`, the curated table
  and [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md) in the same change.
  Remove a central version once no project references the package.

## 8. Run the checks

```bash
dotnet tool restore
dotnet restore
dotnet list package --vulnerable --include-transitive
dotnet build Fenix.slnx -c Debug
scripts/gates.sh
```

Run the affected Expecto suites with `dotnet run --project tests/<Project>`.
Never use `dotnet test`. Run `dotnet fantomas` on changed files.
