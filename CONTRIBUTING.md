# Contributing to Fenix

Thank you for your interest in contributing to Fenix. This guide covers everything you need to know to get started.

## Getting Started

### Prerequisites

- .NET 10 SDK
- Git

### Setup

```bash
git clone https://github.com/anomalyco/fenix.git
cd fenix
dotnet restore
dotnet build
```

### Running Tests

**All test projects use Expecto. They are console apps, NOT `dotnet test` projects.**

```bash
# Run tests for a specific project
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Designer.Tests

# Filter tests
dotnet run --project tests/Fenix.Layout.Tests -- --filter "test name"
```

**NEVER use `dotnet test`.** It produces no output and exits silently because Expecto tests have `[<EntryPoint>]` and are compiled as console executables. `dotnet test` uses VSTest/MTP which does not discover Expecto tests.

## Development Workflow

### Branch Naming

Use descriptive prefixes:

- `feature/description` — new features
- `fix/description` — bug fixes
- `docs/description` — documentation changes

### Making Changes

1. **Understand before editing** — Read the relevant files first. Understand the layer and patterns.
2. **Follow code conventions** — See the conventions section below.
3. **Build before committing** — Always run `dotnet build` to check for type errors.
4. **Test before committing** — Run `dotnet run --project <test-project>` for the affected test project(s).
5. **Format with fantomas** — Run `dotnet fantomas src/ tests/ samples/` on changed files.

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

Strict dependency direction — a lower layer must never reference a higher layer:

```
Core ← Render ← Platform ← Layout ← Dsl ← Controls ← Designer ← IDE
```

- Backend implementations (Skia, Silk) must only implement interfaces from their abstraction layer.
- Use interfaces (`ICanvas`, `ISurface`, `IWindowHost`, `IRenderBackend`) for all backend abstractions.

### Elmish Patterns

- `Model` is an immutable record with all application state.
- `Msg` is a DU of all possible events/messages.
- `update : Msg -> Model -> Model` is a pure function.
- `view : Model -> Element` is a pure function returning the DSL tree.
- `Cmd<'msg>` is a list of imperative commands wrapped as `('msg -> unit) -> unit`.
- Side effects go in `Cmd` — not in `update` or `view`.

### DSL Patterns

- UI is built with computation expression builders: `vstack { ... }`, `hstack { ... }`.
- Leaf elements: `text "..."`, `button "..."`, `textInput { ... }`.
- Props are functions `Prop = Element -> Element` chained in the builder.
- All visual properties go through props — no direct mutation of `Element` fields.
- Custom controls follow `Control.create : ... -> Element` returning a fully configured `Element`.

### Testing Conventions

- Use **Expecto** for unit testing.
- Use **FsCheck** for property-based testing where appropriate.
- Test files mirror source files: `src/Fenix.Layout/LayoutCompute.fs` becomes `tests/Fenix.Layout.Tests/LayoutCompute.Tests.fs`.
- Prefer `test "description" { ... }` with descriptive names.
- Use `Expect.equal`, `Expect.isTrue`, `Expect.hasLength` for assertions.

## Pull Request Process

### Before Submitting

- [ ] Code compiles without warnings (`TreatWarningsAsErrors=true` is on)
- [ ] All tests pass
- [ ] Code is formatted with fantomas
- [ ] New features have tests
- [ ] Breaking changes are documented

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
├── Rendering/
│   ├── Fenix.Render/              Rendering interfaces (ICanvas, ISurface)
│   └── Fenix.Render.Skia/         SkiaSharp implementation
└── Platform/
    ├── Fenix.Platform/            Windowing interfaces (IWindowHost)
    └── Fenix.Platform.Silk/       Silk.NET implementation
```

**Key principle**: If you need to add a new file, first check whether it belongs in an existing project or requires a new one. New projects are expensive — exhaust existing projects first.

## Reporting Issues

- Use GitHub issues.
- Include steps to reproduce.
- Include .NET version and OS.
- Include error messages and stack traces.

## Additional Resources

For AI-assisted development workflows, see `AGENTS.md` in the project root.

## License

By contributing, you agree that your contributions will be licensed under the MIT License.
