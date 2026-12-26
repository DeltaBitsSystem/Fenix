#!/usr/bin/env bash
# Packs every Fenix library into a local NuGet feed with a unique dev version.
# Consumers reference Fenix.Desktop with Version="0.1.0-dev.*" and a nuget.config
# that adds the feed. FENIX_ANDROID=1 packs the Android libraries too. Use --verify to build a clean consumer against the feed.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
feed="${FENIX_FEED:-$HOME/.fenix/packages}"
version="${FENIX_VERSION:-0.1.0-dev.$(date -u +%Y%m%d%H%M%S)}"
keep="${FENIX_FEED_KEEP:-5}"

mkdir -p "$feed"
echo "Packing Fenix $version into $feed"
dotnet pack "$root/Fenix.Packages.slnf" -c Release -o "$feed" -p:Version="$version" -p:FenixRuntimes=all -nologo -v:q

# The Android packages need the .NET Android workload, which most machines that pack do not have.
if [[ "${FENIX_ANDROID:-0}" == 1 ]]; then
    "$root/scripts/fetch-android-natives.sh"
    for project in src/Platform/Fenix.Platform.Android src/Presentation/Fenix.Presentation.WebGPU.Android; do
        dotnet pack "$root/$project" -c Release -o "$feed" -p:Version="$version" -nologo -v:q
    done
fi

# An app that uses the feed gets wgpu-native from this package and from nowhere else.
for library in linux-x64/native/libwgpu_native.so win-x64/native/wgpu_native.dll osx-arm64/native/libwgpu_native.dylib; do
    if ! unzip -Z1 "$feed/Fenix.Gpu.$version.nupkg" | grep -qx "runtimes/$library"; then
        echo "Fenix.Gpu $version was packed without runtimes/$library" >&2
        exit 1
    fi
done

ls "$feed"/*.nupkg | sed -E 's/.*\.([0-9]+\.[0-9]+\.[0-9]+-dev\.[0-9]+)\.nupkg$/\1/' | sort -u | head -n -"$keep" |
    while read -r old; do rm -f "$feed"/*."$old".nupkg "$feed"/*."$old".snupkg; done

if [[ "${1:-}" == "--verify" ]]; then
    consumer="$(mktemp -d)"
    trap 'rm -rf "$consumer"' EXIT
    cat >"$consumer/nuget.config" <<XML
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="fenix-local" value="$feed" />
  </packageSources>
</configuration>
XML
    cat >"$consumer/Consumer.fsproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="Program.fs" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="Fenix.Desktop" Version="$version" />
  </ItemGroup>
</Project>
XML
    cat >"$consumer/Program.fs" <<'FS'
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Elmish
open Fenix.Platform.Sdl
open Fenix.Presentation.WebGPU.Sdl

let view (model: int) (_: int -> unit) = vstack [] [ text (string model) [] ]
let program = Program.mkProgram (fun () -> 0, Cmd.none) (fun _ model -> model, Cmd.none) view
printfn "%s %s" typeof<SdlApplicationHost>.Name typeof<WebGpuSdlPresenter>.Name
FS
    (cd "$consumer" && dotnet build -nologo -v:q)
    echo "Verified: a clean consumer builds against Fenix.Desktop $version"
fi

echo "Apps pick up this pack with: dotnet restore --force-evaluate" >&2
echo "$version"
