# Contributing to Fenix

Thank you for your interest in contributing to Fenix. This guide covers everything you need to know to get started.

## Getting Started

### Prerequisites

- .NET SDK 10.0.300 or a later 10.0.x (pinned by `global.json`)
- Git

### Setup

```bash
git clone https://github.com/anomalyco/fenix.git
cd fenix
dotnet tool restore
dotnet restore
dotnet build Fenix.slnx
```

### Running Tests

**All test projects use Expecto. They are console apps, NOT `dotnet test` projects.**

```bash
# Run tests for a specific project
dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Designer.Tests
dotnet run --project tests/Fenix.IDE.Tests
dotnet run --project tests/Fenix.Platform.Tests
dotnet run --project tests/Fenix.Ai.Tests

dotnet run --project engine/tests/Fenix.Engine.Core.Tests

# Run every suite in order (format, build, suites, smoke runs)
scripts/gates.sh

# Also run the GPU renderer tests and the headless capture (needs a WebGPU adapter)
FENIX_GPU_SMOKE=1 scripts/gates.sh

# Filter tests (Expecto arguments)
dotnet run --project tests/Fenix.Layout.Tests -- --filter "test name"
```

**NEVER use `dotnet test`.** It produces no output and exits silently because Expecto tests have `[<EntryPoint>]` and are compiled as console executables. `dotnet test` uses VSTest/MTP which does not discover Expecto tests.

## Development Workflow

### Branch Naming

Use descriptive prefixes:

- `feature/description` — new features
- `fix/description` — bug fixes
- `refactor/description` — refactoring
- `docs/description` — documentation changes

### Making Changes

1. **Understand before editing** — Read the relevant files first. Understand the layer and patterns.
2. **Follow code conventions** — See the conventions section below.
3. **Build before committing** — Run `dotnet build Fenix.slnx` to check for type errors.
4. **Test before committing** — Run `dotnet run --project <test-project>` for the affected test project(s).
5. **Format with fantomas** — Run `dotnet fantomas src/ tests/ samples/` on changed files.
6. **Run the gates** — `scripts/gates.sh` runs the format check, build, all nine test suites, and the smoke runs in order, failing on the first error.

### Commit Messages

- Use the imperative mood: "Add feature", not "Added feature".
- Keep the subject line under 72 characters.
- Reference the task or issue when applicable: `Fix layout overflow #42`.
- For roadmap work, start the subject with the task ID: `P3.T2 Add real drop targets`.

### Roadmap Work

[ROADMAP.md](ROADMAP.md) is the phase index and `roadmap/plan/` holds the task
rows. Before starting work:

1. Read `AGENTS.md`, `ROADMAP.md`, the current phase plan, and the relevant ADRs.
2. Pick one task. One task is one commit; do not mix unrelated cleanup.
3. Keep the phase row updated: mark `[x]` and append a short `Done <date>:` note,
   or leave the box open and add a `Blocked:` note that names the blocker.
4. Open a draft PR for large tasks so the architecture can be challenged early.
5. Do not claim a suite, screenshot, or manual flow you did not verify.

The task ID in the commit subject is how a change is traced back to the plan.

### Code Conventions

- **No comments** in code unless the logic is genuinely non-obvious. Let types and function names be documentation.
- **No emojis** in code.
- **PascalCase** for types, modules, DUs, records, static members.
- **camelCase** for functions, parameters, let-bindings, private members.
- **No underscores** in identifiers except for module-level constants or interop.
- Use **records** over classes. Use **DUs** over enums. Use **modules** over static classes.
- Use `open` at the top of files — avoid fully qualified names.
- Prefer `let f x = ...` over `let f (x: Type) = ...` — type annotations only where inference is ambiguous or at public API boundaries.
- Use `'T` for generic type parameters.
- Prefer `{| ... |}` anonymous records only for ad-hoc local data.
- Use `{ ... with ... }` copy-and-update expressions for immutable mutations.
- Prefer `match` expressions with exhaustive patterns over `if/then/else`.
- Use `Result` and `Option` for fallible operations — avoid exceptions for control flow.

### Architecture Rules

Strict dependency direction — a lower layer must never reference a higher layer.
The full rules are in [AGENTS.md](AGENTS.md) and `roadmap/architecture.md`:

- `Fenix.Core` is the base; `Fenix.Render` and `Fenix.Platform` are independent siblings that must not reference each other.
- `Fenix.Presentation` is the only abstraction allowed to compose a platform window with a render canvas.
- `Fenix.Dsl`, `Fenix.Controls`, and `Fenix.Elmish` build above the core layers; `Fenix.Designer` and `Fenix.IDE` sit on top.
- Backend implementations (WebGPU, SDL) must only implement interfaces from their abstraction layer, and only `Fenix.Presentation.WebGPU.Sdl` may reference both a platform backend and a renderer backend.
- Silk.NET may be referenced only from the GPU backend projects; `scripts/gates.sh` enforces this. See [docs/dependency-policy.md](docs/dependency-policy.md).
- Use interfaces (`ICanvas`, `IWindow`, `IApplicationHost`, `IFrameScheduler`, `IDispatcher`, `IPresenter`) for all backend abstractions.

### Elmish Patterns

- `Model` is an immutable record with all application state.
- `Msg` is a DU of all possible events/messages.
- `update : Msg -> Model -> Model` is a pure function.
- `view : Model -> Element` is a pure function returning the DSL tree.
- `Cmd<'msg>` is a list of imperative commands wrapped as `('msg -> unit) -> unit`.
- Side effects go in `Cmd` — not in `update` or `view`.

### DSL Patterns

- UI is built with builder functions: `vstack [props] [children]`, `hstack [props] [children]`.
- Leaf elements: `text "..." [props]`, `button "..." [props]`, `textInput "placeholder" [props]`.
- Props are functions `Prop = Element -> Element` listed in the builder's first argument.
- All visual properties go through props — no direct mutation of `Element` fields.
- Custom controls follow `Control.create : ... -> Element` returning a fully configured `Element`.

### Testing Conventions

- Use **Expecto** for unit testing.
- Use **FsCheck** for property-based testing where appropriate.
- Test files mirror source files: `src/Fenix.Layout/LayoutCompute.fs` becomes `tests/Fenix.Layout.Tests/LayoutCompute.Tests.fs`.
- Prefer `test "description" { ... }` with descriptive names.
- Use `Expect.equal`, `Expect.isTrue`, `Expect.hasLength` for assertions.

## AI-Assisted Contributions

AI agents are first-class contributors, but a human owns every change. Agents
follow the task loop in [ROADMAP.md](ROADMAP.md#how-an-ai-agent-implements-this-roadmap):
pick the first unchecked task whose dependencies are met, make the smallest durable
change, run the gates, update the task row, and make one task one commit.

- Give the agent `AGENTS.md` and the phase plan, not just the immediate file.
- Require the agent to build and test the projects it touched.
- Review the diff for invented APIs, missing tests, dead code, and secrets.
- Disclose substantial agent involvement in the PR description.
- Never let an agent commit credentials, tokens, or generated build output.

The same review and verification rules apply to agent-authored and human-authored
work.

## Pull Request Process

Use the pull request template. It mirrors the checklist below.

### Before Submitting

- [ ] Code compiles without warnings (`TreatWarningsAsErrors=true` is on)
- [ ] All nine suites pass (`scripts/gates.sh`)
- [ ] Code is formatted with fantomas
- [ ] New features have tests
- [ ] The roadmap row is updated when this completes a task
- [ ] Breaking changes are documented
- [ ] No build artifacts, secrets, or tokens are committed

### PR Description Template

Include in your PR description:

- What changed and why
- Related issue number (if applicable)
- Screenshots (if UI changed)

### Review Checklist

Reviewers will verify:

- Follows architecture layering
- Maintains 100% F# purity
- Types are immutable
- Functions are pure (no side effects unless needed)
- Has tests
- No secrets or keys committed

## Project Structure

```
src/
├── Fenix.Core/                    Primitive types — zero dependencies
├── Fenix.Layout/                  Flexbox layout engine
├── Fenix.Dsl/                     UI DSL (Element, Prop, builders, paint, hittest)
├── Fenix.Elmish/                  MVU runtime (Cmd, Program, Render)
├── Fenix.Controls/                Widget library
├── Fenix.Designer/                Visual designer
├── Fenix.IDE/                     Fenix Studio
├── Gpu/
│   └── Fenix.Gpu/                 Shared WebGPU context and resource ownership
├── Rendering/
│   ├── Fenix.Render/              Rendering interfaces (ICanvas)
│   └── Fenix.Render.WebGPU/       WebGPU canvas and FreeType text
├── Platform/
│   ├── Fenix.Platform/            Platform contracts (IWindow, IApplicationHost)
│   ├── Fenix.Platform.Sdl/        SDL3 implementation
│   └── Fenix.Platform.Headless/   Headless fakes for tests
└── Presentation/
    ├── Fenix.Presentation/        IPresenter, FrameInfo
    └── Fenix.Presentation.WebGPU.Sdl/  Window-to-canvas bridge (WebGPU over SDL)

engine/                            First engine slice (GPU-free core, WebGPU renderer, samples, tests)
```

**Key principle**: If you need to add a new file, first check whether it belongs in an existing project or requires a new one. New projects are expensive — exhaust existing projects first.

## Reporting Issues

- Use the issue templates: bug report or feature request.
- Include steps to reproduce, the Fenix commit, .NET SDK version, and OS.
- Include error messages and stack traces; redact tokens and private paths.
- Check `ROADMAP.md` and the phase plans before filing a feature request.
- Report vulnerabilities privately through the Security tab, following
  [SECURITY.md](SECURITY.md). Do not open a public issue.

Label conventions for maintainers are in [docs/labels.md](docs/labels.md).

## Additional Resources

- [AGENTS.md](AGENTS.md) — code conventions, architecture rules, AI workflow
- [ROADMAP.md](ROADMAP.md) — phase index and exit criteria
- [docs/dependency-policy.md](docs/dependency-policy.md) — how a third-party library enters the stack
- [docs/release-checklist.md](docs/release-checklist.md) — release steps and versioning rules
- [CHANGELOG.md](CHANGELOG.md) — release history
- [docs/async.md](docs/async.md) — cancellable async commands and HTTP
- [docs/labels.md](docs/labels.md) — issue and roadmap label conventions
- [SECURITY.md](SECURITY.md) — private vulnerability reporting

## License

By contributing, you agree that your contributions will be licensed under the MIT License.
