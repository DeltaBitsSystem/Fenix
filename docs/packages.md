# Packages

Fenix is consumed as a set of NuGet packages, not as a source checkout. Until
packages are published, they live in a local folder feed.

## Pack into the local feed

```bash
scripts/pack-local.sh            # pack every library
scripts/pack-local.sh --verify   # also build a clean consumer against the feed
```

- Feed: `~/.fenix/packages` (override with `FENIX_FEED`).
- Version: `0.1.0-dev.<UTC timestamp>`, unique per run, so the NuGet cache
  never serves a stale build. Override with `FENIX_VERSION`.
- The script keeps the last 5 versions in the feed (`FENIX_FEED_KEEP`).
- `Fenix.Packages.slnf` lists the packable library projects under `src/`.

## Consume from an app

Add `Fenix.Desktop` for the batteries-included desktop stack, or reference individual layer packages (`Fenix.Core`, `Fenix.Layout`, `Fenix.Dsl`, `Fenix.Controls`, `Fenix.Icons`, `Fenix.Elmish`):

```xml
<PackageReference Include="Fenix.Desktop" Version="0.1.0-dev.*" />
```

with a `nuget.config` next to the project:

```xml
<configuration>
  <packageSources>
    <add key="fenix-local" value="/home/you/.fenix/packages" />
  </packageSources>
</configuration>
```

The floating `0.1.0-dev.*` version resolves to the newest pack when NuGet
re-evaluates the project. NuGet skips that when the project file did not
change, so after `scripts/pack-local.sh` refresh the app once:

```bash
dotnet restore --force-evaluate
```

Studio does this for you: its build and run commands force re-evaluation
when the feed has a pack newer than the project's last restore.

## What the packages contain

| Package | Contents |
|---|---|
| `Fenix.Controls` | Reusable UI controls |
| `Fenix.Icons` | Apache 2.0 Material Design icon glyphs and `Icon.draw` |
| `Fenix.Desktop` | `App.run`, scenes, offscreen snapshots and visual checks ([devtools.md](devtools.md)); depends on Elmish, SDL3 platform and the WebGPU/SDL presenter |
| `Fenix.Core`, `Fenix.Layout`, `Fenix.Dsl`, `Fenix.Controls`, `Fenix.Elmish` | Modular toolkit layers (adopt what you need) |
| `Fenix.Render`, `Fenix.Render.WebGPU`, `Fenix.Gpu` | Renderer contract, WebGPU canvas with embedded fonts, GPU context |
| `Fenix.Platform`, `Fenix.Platform.Sdl`, `Fenix.Platform.Headless` | Platform contracts, SDL3 backend, test fakes |
| `Fenix.Presentation`, `Fenix.Presentation.WebGPU.Sdl` | Presenter contract and the WebGPU-over-SDL bridge |

Native assets: wgpu comes from `Silk.NET.WebGPU.Native.Wgpu`, FreeType from
`AlvorKit.FreeType.Native`. SDL3 is loaded from the system on Linux; a
packaged SDL3 for Windows/macOS is still open (P8.T1/P8.T2).

Packages declare `FSharp.Core >= 11.0.102`, the same version the repo pins in
`Directory.Packages.props` and the one `FSharp.Compiler.Service` 43.14.102
requires, so the toolkit, the IDE and the apps built on it share one F#
runtime. An app on an older .NET 11 SDK band must reference FSharp.Core
11.0.102 explicitly to avoid a downgrade error.
