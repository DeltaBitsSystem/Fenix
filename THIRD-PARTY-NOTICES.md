# Third-party notices

This file lists third-party packages and bundled assets used by Fenix. It is
maintained by hand until the notice generation step in the release checklist
exists (P7.T8). Versions match `Directory.Packages.props`.

Where a license is not recorded here, the package's own license file and
metadata are authoritative; see the package page on NuGet.org.

## NuGet packages (central versions)

| Package | Version | License | Notes |
|---|---|---|---|
| Silk.NET.Core | 2.23.0 | MIT | Silk.NET binding base. |
| Silk.NET.WebGPU | 2.23.0 | MIT | WebGPU bindings used by `Fenix.Gpu` and the WebGPU backends. |
| Silk.NET.WebGPU.Native.Wgpu | 2.23.0 | MIT (binding); see package | Native loader for wgpu-native. The bundled wgpu-native binary is distributed under its upstream license; see package. |
| AlvorKit.FreeType.Native | 2.14.3.9 | See package | Per-RID native FreeType assets. FreeType itself is distributed under the FreeType License or GPLv2 at the user's option. |
| Expecto | 11.1.0 | MIT | Test framework. Used only by test projects. |
| FsCheck | 2.16.6 | BSD-3-Clause | Property-based testing. Used only by test projects. |
| FSharp.Core | 11.0.102 | MIT | F# runtime library. |
| FSharp.Compiler.Service | 43.14.102 | MIT | F# compiler services. |
| BenchmarkDotNet | 0.14.0 | MIT | Benchmark project only (`benchmarks/`). |
| Vezel.Zig.Sdk | 7.0.115 | 0BSD | Build-time MSBuild SDK for the terminal PTY helper. The Zig toolset is restored at build time and is not shipped as a runtime package. |

Transitive packages are not enumerated here. They are listed by
`dotnet list package --include-transitive`.

## Bundled fonts

Fenix embeds these fonts in `Fenix.Render.WebGPU`. The unchanged font files and
their license texts are in `assets/fonts/`.

| Font | Version | Copyright | License |
|---|---|---|---|
| Inter (Regular, Bold, Italic, Bold Italic) | 4.1 | Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter) | SIL Open Font License 1.1 (OFL-1.1) |
| JetBrains Mono (Regular, Bold, Italic, Bold Italic) | 2.304 | Copyright 2020 The JetBrains Mono Project Authors (https://github.com/JetBrains/JetBrainsMono) | SIL Open Font License 1.1 (OFL-1.1) |
| Barlow Condensed (SemiBold, ExtraBold) | 1.422 | Copyright 2017 The Barlow Project Authors (https://github.com/jpt/barlow) | SIL Open Font License 1.1 (OFL-1.1) |

Full license texts: `assets/fonts/Inter-LICENSE.txt`,
`assets/fonts/JetBrainsMono-LICENSE.txt` and
`assets/fonts/BarlowCondensed-LICENSE.txt`.

## Bundled game source

`games/FootballManager/FootballEngine.Core` is the FootballEngine simulation
core, Copyright the FootballEngine contributors, distributed under the GNU
General Public License v3.0. Its license text is
`games/FootballManager/LICENSE`. The Fenix toolkit and the rest of this
repository remain under the MIT license; the game is a separate, GPLv3 work
that links the MIT toolkit.

## System libraries (not bundled)

- SDL3 is used through Fenix's own P/Invoke layer (ADR-0002). It is a system
  library that the application environment supplies. Fenix does not
  redistribute SDL3 binaries. SDL is distributed under the zlib license.
