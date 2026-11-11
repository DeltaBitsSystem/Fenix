## Summary

<!-- What changed and why. Link the roadmap task, for example P3.T2. -->

## Related issue or roadmap task

<!-- Issue number or task ID. Write "none" when there is no tracked task. -->

## Changes

<!-- Bullet the user-visible and internal changes. -->

## Verification

<!-- List the exact commands run and their results. Do not claim a suite you did not run. -->

- [ ] `dotnet build Fenix.slnx -c Debug`
- [ ] Affected Expecto suites run with `dotnet run --project tests/<Project>`
- [ ] `dotnet fantomas` on changed files
- [ ] Smoke run for UI changes

## Checklist

- [ ] Follows the layer rules in `AGENTS.md`; no lower layer references a higher layer
- [ ] 100% F#; no C#, JavaScript, or CSS added
- [ ] Types are immutable and `update`/`view` remain pure
- [ ] Side effects live in `Cmd`, not in `update` or `view`
- [ ] New behavior has tests; no `dotnet test` was used
- [ ] Formatting and warnings are clean (`TreatWarningsAsErrors=true`)
- [ ] Documentation or samples updated when behavior or public API changed
- [ ] Layer rules in `roadmap/architecture.md` hold; no new project without a roadmap task and an ADR
- [ ] User-visible behavior is exposed through the machine interface, or the PR says why not
- [ ] Docs updated: phase row, CHANGELOG `Unreleased` for user-visible changes, and affected README/AGENTS/roadmap text
- [ ] Phase row updated when this completes a roadmap task
- [ ] Commands run and their results are recorded in the commit message
- [ ] No build artifacts, secrets, API keys, or tokens are committed

## Screenshots

<!-- Required for visible UI changes. Drag images here. -->

## Breaking changes

<!-- Describe migration steps, or write "none". -->
