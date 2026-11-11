# Release checklist

> Status: policy and manual checklist. Last updated: 2026-11-11.

Fenix has no published packages yet. Steps that depend on unfinished work are
marked **(blocked)** with the task that unblocks them. Do not claim a step as
done until it has been run.

`scripts/release.sh` (P7.T8) does not exist yet. Until it does, this checklist
is run by hand.

## Before the release

- [ ] Working tree is clean and the release commit is on `main`.
- [ ] Roadmap rows in scope are `[x]` with a dated `Done` note. Open or
      `Blocked:` rows are listed in the release notes.
- [ ] `CHANGELOG.md` `Unreleased` entries cover every user-visible change, and
      breaking changes are listed under `Removed` or `Changed` with the word
      "Breaking".
- [ ] ADRs exist for any changed package contract or dependency graph
      (ADR-0010).

## Gates

- [ ] `scripts/gates.sh` passes on a clean checkout (format check, build, all
      suites, IDE and `Sample.Counter` smoke runs).
- [ ] `FENIX_GPU_SMOKE=1 scripts/gates.sh` passes on a host with a compatible
      WebGPU adapter.
- [ ] CI is green on Linux, Windows and macOS for the release commit
      **(blocked: the repository has no remote and CI has not run; see
      [docs/ci.md](ci.md))**.
- [ ] Performance budgets pass, using the report mode in
      [docs/performance.md](performance.md).
- [ ] `dotnet list package --vulnerable --include-transitive` reports no
      unaddressed advisories.

## Packages and notices

- [ ] Every package in `Directory.Packages.props` is listed in
      [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md), and each license
      matches the package metadata.
- [ ] Version numbers follow the [versioning rules](#versioning).
- [ ] `dotnet pack Fenix.slnx -c Release` produces the full package set with
      symbols **(blocked: P7.T2)**.
- [ ] A scratch consumer outside the repository restores and builds the
      packages **(blocked: P7.T3)**.
- [ ] Packages are published to the agreed feed **(blocked: no publishing
      pipeline or feed configured)**.

## Tag and notes

- [ ] Move `Unreleased` entries under the new version heading with the release
      date. Start a new empty `Unreleased` section.
- [ ] Create an annotated tag `vX.Y.Z` on the release commit.
- [ ] Publish release notes from the CHANGELOG section for this version.
- [ ] Push the tag and release notes only after the maintainer approves.

## After the release

- [ ] Start the next `Unreleased` section.
- [ ] Record any release-process problems as roadmap tasks under P7.T8.

## Versioning

Fenix follows [Semantic Versioning 2.0.0](https://semver.org/) once it reaches
1.0. Until then the rules below apply.

- **Lockstep versions.** All first-party `Fenix.*` packages share one version
  number, as ADR-0010 requires for 0.x.
- **Pre-1.0 (0.y.z).** The public API is not stable. A breaking change to a
  public API or package contract bumps the minor version (`0.y+1.0`). A fix or
  additive change bumps the patch version. Every breaking change is recorded in
  `CHANGELOG.md` and needs an ADR entry.
- **1.0 and later.** `MAJOR.MINOR.PATCH` follows semver strictly. A breaking
  change to a package contract needs an ADR and a major version (ADR-0010).
- **Pre-releases.** Use `-alpha.N` or `-preview.N` suffixes for packages
  published before the API is stable.
- **Version source.** No version property exists in the build yet. Set it in
  one place (not per project) when P7.T2 lands.
- **Breaking-change policy.** A change is breaking when it removes or renames a
  public type, member or module, changes a signature or its behavior in a way
  callers can observe, or changes the published dependency graph. Such a change
  must name the migration path in the CHANGELOG entry.
