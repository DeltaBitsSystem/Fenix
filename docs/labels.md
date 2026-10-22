# Labels

Labels describe type, area, roadmap phase, size, and state. Keep them stable;
roadmap task IDs belong in the issue title or body, not in labels.

## Type

| Label | Use |
|---|---|
| `bug` | Reproducible defect in shipped or documented behavior |
| `enhancement` | New capability or a meaningful improvement |
| `documentation` | Docs, samples, or comments only |
| `performance` | Measured regression or budget work |
| `security` | Public follow-up after a private advisory; never the report itself |
| `dependencies` | Package or toolchain updates |

## Area

`area:core`, `area:layout`, `area:dsl`, `area:elmish`, `area:controls`,
`area:designer`, `area:studio`, `area:ai`, `area:platform`, `area:render`,
`area:docs`, `area:build`.

Use one area when possible. Cross-cutting work can carry two.

## Roadmap

Use the phase label plus the task ID in the title:

| Label | Meaning |
|---|---|
| `phase:p0` .. `phase:p8` | Work that belongs to a roadmap phase |
| `phase:post` | Explicitly deferred or future research |

Example title: `P3.T4 Drag controls from the toolbox`.

Do not create one label per task. The phase plan is the task index, and the
issue body links to it.

## Size

| Label | Meaning |
|---|---|
| `size:S` | One focused change, one test file, no migrations |
| `size:M` | Several modules or one new capability with tests |
| `size:L` | Cross-cutting work with a migration or multiple subsystems |

Size is an estimate, not a gate. Re-label when the work grows.

## State

| Label | Use |
|---|---|
| `needs-triage` | New issue, not yet reviewed |
| `blocked` | Cannot proceed; the issue body names the blocker |
| `good-first-task` | Small, well-scoped, mentor available |
| `help-wanted` | Maintainers want an external contributor |
| `needs-repro` | Bug report lacks a minimal reproduction |
| `stale` | No activity for 30 days; closed after another 14 days |

`blocked` must include a `Blocked:` line in the issue body and, for roadmap
work, in the phase plan row.

## Triage flow

1. Apply one type and one area label.
2. Apply a phase label when the work maps to a roadmap task; otherwise leave
   it unlabeled until planning.
3. Add `needs-repro` for bug reports without steps, logs, or a version.
4. Assign a milestone only when the work is committed to the current phase.
5. Remove `needs-triage` once a maintainer has confirmed scope and labels.

## Roadmap phase work

- The phase plan row is the source of truth for status.
- One task is one commit with the task ID in the subject.
- The commit updates only its own row and records `Done` or `Blocked`.
- Agents and humans follow the same flow; see `AGENTS.md`.
