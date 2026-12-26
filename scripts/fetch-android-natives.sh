#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
native_root="$root/src/Presentation/Fenix.Presentation.WebGPU.Android/native/android"
freetype_version="${FREETYPE_VERSION:-2.13.3}"
android_api="${ANDROID_API:-26}"
android_abis="${ANDROID_ABIS:-arm64-v8a x86_64}"
force_build="${FORCE_NATIVE_REBUILD:-0}"

if [[ "${1:-}" == "--force" ]]; then
    force_build=1
fi

for abi in $android_abis; do
    mkdir -p "$native_root/$abi"
done

tmp_dir="$(mktemp -d)"
trap 'rm -rf "$tmp_dir"' EXIT

find_ndk() {
    if [[ -n "${ANDROID_NDK_HOME:-}" && -d "$ANDROID_NDK_HOME" ]]; then
        echo "$ANDROID_NDK_HOME"
        return 0
    fi

    local sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}}"
    if [[ -d "$sdk/ndk" ]]; then
        local latest
        latest="$(ls -1d "$sdk/ndk"/* 2>/dev/null | sort -V | tail -n 1 || true)"
        if [[ -n "$latest" ]]; then
            echo "$latest"
            return 0
        fi
    fi

    return 1
}

# A library of another release loads and then fails at its first call, so the one that is there has to be this one.
wgpu_version="$(sed -n 's:.*<WgpuVersion>\(.*\)</WgpuVersion>.*:\1:p' "$root/native/webgpu/runtimes.props")"

has_wgpu() {
    [[ -f "$native_root/$1/libwgpu_native.so" && "$(cat "$native_root/$1/wgpu.version" 2>/dev/null)" == "$wgpu_version" ]]
}

# The same pinned release as the desktop: version and checksums come from native/webgpu/runtimes.props.
fetch_wgpu() {
    local abi="$1" runtime="$2"
    local pins="$root/native/webgpu/runtimes.props"
    local releases line zip sum
    releases="$(sed -n 's:.*<WgpuReleases>\(.*\)</WgpuReleases>.*:\1:p' "$pins")"
    line="$(grep "Include=\"$runtime\"" "$pins")"
    zip="$(sed 's/.*Zip="\([^"]*\)".*/\1/' <<<"$line")"
    sum="$(sed 's/.*Sha256="\([^"]*\)".*/\1/' <<<"$line")"
    curl -fsSL "$releases/$zip" -o "$tmp_dir/$zip"
    echo "$sum  $tmp_dir/$zip" | sha256sum -c --quiet
    unzip -qo "$tmp_dir/$zip" -d "$tmp_dir/$runtime"
    cp -f "$tmp_dir/$runtime/lib/libwgpu_native.so" "$native_root/$abi/libwgpu_native.so"
    echo "$wgpu_version" >"$native_root/$abi/wgpu.version"
    echo "Installed $native_root/$abi/libwgpu_native.so $wgpu_version"
}

ensure_freetype_source() {
    local ft_src="$tmp_dir/freetype-$freetype_version"
    if [[ ! -d "$ft_src" ]]; then
        local ft_tar="freetype-${freetype_version}.tar.xz"
        local ft_url="https://download.savannah.gnu.org/releases/freetype/${ft_tar}"
        echo "Downloading FreeType ${freetype_version}..."
        curl -fsSL "$ft_url" -o "$tmp_dir/$ft_tar"
        tar -xf "$tmp_dir/$ft_tar" -C "$tmp_dir"
    fi
}

build_freetype_cmake() {
    local ndk="$1"
    local android_abi="$2"
    local toolchain="$ndk/build/cmake/android.toolchain.cmake"
    local ft_src="$tmp_dir/freetype-$freetype_version"
    local ft_build="$tmp_dir/ft-build-$android_abi"

    ensure_freetype_source
    cmake -S "$ft_src" -B "$ft_build" \
        -DCMAKE_TOOLCHAIN_FILE="$toolchain" \
        -DANDROID_ABI="$android_abi" \
        -DANDROID_PLATFORM="android-${android_api}" \
        -DCMAKE_BUILD_TYPE=Release \
        -DBUILD_SHARED_LIBS=ON \
        -DFT_DISABLE_ZLIB=ON \
        -DFT_DISABLE_BZIP2=ON \
        -DFT_DISABLE_PNG=ON \
        -DFT_DISABLE_HARFBUZZ=ON \
        -DFT_DISABLE_BROTLI=ON >/dev/null

    cmake --build "$ft_build" --parallel >/dev/null
    cp -f "$ft_build/libfreetype.so" "$native_root/$android_abi/libfreetype.so"
    echo "Installed $native_root/$android_abi/libfreetype.so"
}

build_freetype_autotools() {
    local ndk="$1"
    local android_abi="$2"
    local target_triple="$3"
    local host_triple="$4"
    local ft_src="$tmp_dir/freetype-$freetype_version"
    local ft_build="$tmp_dir/ft-build-$android_abi"
    local ft_stage="$tmp_dir/ft-stage-$android_abi"
    local llvm_bin="$ndk/toolchains/llvm/prebuilt/linux-x86_64/bin"

    ensure_freetype_source
    mkdir -p "$ft_build" "$ft_stage"
    (
        cd "$ft_build"
        CC="${llvm_bin}/${target_triple}${android_api}-clang" \
        AR="${llvm_bin}/llvm-ar" \
        RANLIB="${llvm_bin}/llvm-ranlib" \
        STRIP="${llvm_bin}/llvm-strip" \
        CFLAGS="-O2 -fPIC" \
        LDFLAGS="-Wl,-soname,libfreetype.so -Wl,-z,max-page-size=16384" \
        "$ft_src/configure" \
            --host="$host_triple" \
            --prefix="/usr" \
            --enable-shared \
            --disable-static \
            --without-zlib \
            --without-bzip2 \
            --without-png \
            --without-harfbuzz \
            --without-brotli >/dev/null

        make -j"$(nproc)" >/dev/null
        make DESTDIR="$ft_stage" install >/dev/null
    )

    local built_so
    built_so="$(find "$ft_stage" -name 'libfreetype.so*' -type f | head -n 1)"
    if [[ -z "$built_so" ]]; then
        echo "Error: libfreetype.so not produced for $android_abi" >&2
        exit 1
    fi

    cp -f "$built_so" "$native_root/$android_abi/libfreetype.so"
    "${llvm_bin}/llvm-strip" --strip-unneeded "$native_root/$android_abi/libfreetype.so" || true
    echo "Installed $native_root/$android_abi/libfreetype.so"
}

if ! ndk="$(find_ndk)"; then
    echo "Error: Android NDK not found. Set ANDROID_NDK_HOME or ANDROID_HOME." >&2
    exit 1
fi

for abi in $android_abis; do
    case "$abi" in
        arm64-v8a)
            runtime="android-arm64"
            clang_target="aarch64-linux-android"
            ;;
        x86_64)
            runtime="android-x64"
            clang_target="x86_64-linux-android"
            ;;
        *)
            echo "Unsupported ABI: $abi" >&2
            exit 1
            ;;
    esac

    if [[ "$force_build" == "1" ]] || ! has_wgpu "$abi"; then
        fetch_wgpu "$abi" "$runtime"
    fi

    if [[ "$force_build" == "1" || ! -f "$native_root/$abi/libfreetype.so" ]]; then
        if command -v cmake >/dev/null 2>&1; then
            build_freetype_cmake "$ndk" "$abi"
        elif command -v make >/dev/null 2>&1; then
            build_freetype_autotools "$ndk" "$abi" "$clang_target" "$clang_target"
        else
            echo "Error: neither cmake nor make found for libfreetype.so." >&2
            exit 1
        fi
    fi
done
