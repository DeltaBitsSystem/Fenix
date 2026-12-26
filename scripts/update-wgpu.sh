#!/usr/bin/env bash
# Moves Fenix to another release of wgpu-native: headers, checksums and generated bindings.
#   scripts/update-wgpu.sh v29.0.1.1
# Then build: the compiler lists what the new version changed.
set -euo pipefail
cd "$(dirname "$0")/.."

version="${1:?usage: scripts/update-wgpu.sh <version>}"
releases="https://github.com/gfx-rs/wgpu-native/releases/download/$version"
folder="$(mktemp -d)"
trap 'rm -rf "$folder"' EXIT

runtimes="
linux-x64     linux-x86_64         libwgpu_native.so
linux-arm64   linux-aarch64        libwgpu_native.so
win-x64       windows-x86_64-msvc  wgpu_native.dll
win-arm64     windows-aarch64-msvc wgpu_native.dll
osx-x64       macos-x86_64         libwgpu_native.dylib
osx-arm64     macos-aarch64        libwgpu_native.dylib
android-arm64 android-aarch64      libwgpu_native.so
android-x64   android-x86_64       libwgpu_native.so
"

{
    echo '<Project>'
    echo '  <!-- Written by scripts/update-wgpu.sh. The checksum is the one of the downloaded zip. -->'
    echo '  <PropertyGroup>'
    echo "    <WgpuVersion>$version</WgpuVersion>"
    echo "    <WgpuReleases>https://github.com/gfx-rs/wgpu-native/releases/download/$version</WgpuReleases>"
    echo '  </PropertyGroup>'
    echo '  <ItemGroup>'
    while read -r runtime asset file; do
        [[ -n "$runtime" ]] || continue
        zip="wgpu-$asset-release.zip"
        curl -fsSL "$releases/$zip" -o "$folder/$zip"
        sum="$(sha256sum "$folder/$zip" | cut -d' ' -f1)"
        echo "    <WgpuRuntime Include=\"$runtime\" Zip=\"$zip\" Library=\"$file\" Sha256=\"$sum\" />"
    done <<<"$runtimes"
    echo '  </ItemGroup>'
    echo '</Project>'
} >"$folder/runtimes.props"

mkdir -p native/webgpu
unzip -qo "$folder/wgpu-linux-x86_64-release.zip" -d "$folder/linux"
cp "$folder/linux/include/webgpu/webgpu.h" "$folder/linux/include/webgpu/wgpu.h" native/webgpu/
cp "$folder/runtimes.props" native/webgpu/runtimes.props
echo "$version" >native/webgpu/version.txt
dotnet fsi scripts/generate-webgpu.fsx
