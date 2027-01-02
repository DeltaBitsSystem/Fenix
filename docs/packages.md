# Packages

Fenix is consumed as a set of NuGet packages (`Fenix.*`), either from NuGet.org or from the local folder feed during offline development.

## Publish to NuGet.org

`.github/workflows/publish-nuget.yml` packs and pushes `Fenix.Packages.slnf` automatically:

- **Push to `main`**: publishes prerelease `0.1.0-alpha.<run_number>`.
- **Push a `v*` tag** (for example `v0.1.0-alpha.1` or `v0.1.0`): publishes that exact version.
- **Manual `workflow_dispatch`**: accepts an optional `version` override.

Requires **Trusted Publishing (OIDC)** — no long-lived API keys needed:

1. On **nuget.org** → Profile → **Trusted Publishing**, add a policy:
   - **Repository Owner**: `DeltaBitsSystem`
   - **Repository**: `Fenix`
   - **Workflow File**: `publish-nuget.yml`
   - **Environment**: *(leave blank)*
2. In GitHub (`Settings -> Secrets and variables -> Actions -> Variables`), add **`NUGET_USER`** with your exact NuGet.org username.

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
<PackageReference Include="Fenix.Desktop" Version="0.1.0-alpha.*" />
```

Apps that also keep a `external/Fenix` submodule can toggle between the submodule and the NuGet package with an MSBuild property (`-p:UseFenixPackages=true` or `<UseFenixPackages>true</UseFenixPackages>`).

For the local folder feed (`0.1.0-dev.*`), add a `nuget.config` next to the project:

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

## What the packages contain

| Package | Contents |
|---|---|
| `Fenix.Controls` | Reusable UI controls |
| `Fenix.Icons` | MIT Tabler line icon glyphs and `Icon.draw` |
| `Fenix.Desktop` | `App.run`, scenes, offscreen snapshots and visual checks ([devtools.md](devtools.md)); depends on Elmish, SDL3 platform and the WebGPU/SDL presenter |
| `Fenix.Core`, `Fenix.Layout`, `Fenix.Dsl`, `Fenix.Controls`, `Fenix.Elmish` | Modular toolkit layers (adopt what you need) |
| `Fenix.Render`, `Fenix.Render.WebGPU`, `Fenix.Gpu` | Renderer contract, WebGPU canvas, GPU context |
| `Fenix.Fonts`, `Fenix.Render.Pdf` | Embedded and installed fonts, their outlines and text shaping, all managed; PDF documents drawn through `ICanvas` |
| `Fenix.Platform.Web` | A browser page as a window, and its canvas as a renderer ([web.md](web.md)) |
| `Fenix.Platform`, `Fenix.Platform.Sdl`, `Fenix.Platform.Headless` | Platform contracts, SDL3 backend, test fakes |
| `Fenix.Presentation`, `Fenix.Presentation.WebGPU.Sdl` | Presenter contract and the WebGPU-over-SDL bridge |

Native assets: wgpu comes inside `Fenix.Gpu`, FreeType from
`AlvorKit.FreeType.Native`, and SDL3 from `ppy.SDL3-CS` (its native files only),
so an application needs nothing installed.

Packages declare `FSharp.Core >= 11.0.101`, matching the implicit `.NET 11.0.100` SDK version, so consumer apps need no manual `FSharp.Core` pin or override.

To package a game for its players instead, see [content.md](content.md).
