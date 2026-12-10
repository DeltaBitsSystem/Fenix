#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
native_root="$root/src/Presentation/Fenix.Presentation.WebGPU.Android/native/android"
wgpu_version="${WGPU_VERSION:-33133da4ec5a0174cb21539ef2d3346f75200411}"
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

find_libclang() {
    local ndk="$1"
    for dir in \
        "$ndk/toolchains/llvm/prebuilt/linux-x86_64/lib64" \
        "$ndk/toolchains/llvm/prebuilt/linux-x86_64/lib" \
        "/usr/lib" \
        "/usr/lib/x86_64-linux-gnu"; do
        if compgen -G "$dir/libclang.so*" >/dev/null 2>&1; then
            echo "$dir"
            return 0
        fi
    done
    return 1
}

ensure_wgpu_source() {
    local wgpu_src="$tmp_dir/wgpu-native"
    if [[ ! -d "$wgpu_src" ]]; then
        echo "Fetching gfx-rs/wgpu-native (${wgpu_version})..."
        git init -q "$wgpu_src"
        git -C "$wgpu_src" remote add origin https://github.com/gfx-rs/wgpu-native.git
        git -C "$wgpu_src" fetch -q --depth 1 origin "$wgpu_version"
        git -C "$wgpu_src" checkout -q FETCH_HEAD
        git -C "$wgpu_src" submodule update -q --init --recursive --depth 1
    fi
}

build_wgpu_cargo() {
    local ndk="$1"
    local android_abi="$2"
    local rust_target="$3"
    local clang_target="$4"
    local llvm_bin="$ndk/toolchains/llvm/prebuilt/linux-x86_64/bin"
    local linker="${llvm_bin}/${clang_target}${android_api}-clang"
    local ar="${llvm_bin}/llvm-ar"
    local strip="${llvm_bin}/llvm-strip"
    local wgpu_src="$tmp_dir/wgpu-native"
    local target_upper
    target_upper="$(echo "$rust_target" | tr '[:lower:]-' '[:upper:]_')"
    local target_under
    target_under="$(echo "$rust_target" | tr '-' '_')"

    ensure_wgpu_source

    local libclang_dir=""
    if libclang_dir="$(find_libclang "$ndk")"; then
        export LIBCLANG_PATH="$libclang_dir"
    fi

    local ndk_sysroot="$ndk/toolchains/llvm/prebuilt/linux-x86_64/sysroot"
    local clang_res_dir
    clang_res_dir="$(ls -1d "$ndk/toolchains/llvm/prebuilt/linux-x86_64/lib/clang"/* 2>/dev/null | head -n 1 || true)"

    echo "Building libwgpu_native.so (${wgpu_version}) for ${android_abi} (${rust_target})..."
    (
        cd "$wgpu_src"
        export "CARGO_TARGET_${target_upper}_LINKER=$linker"
        export "CC_${target_under}=$linker"
        export "AR_${target_under}=$ar"
        export BINDGEN_EXTRA_CLANG_ARGS="--sysroot=$ndk_sysroot${clang_res_dir:+ -resource-dir $clang_res_dir} -isystem $ndk_sysroot/usr/include/$clang_target -isystem $ndk_sysroot/usr/include"
        export RUSTFLAGS="-C link-arg=-Wl,-z,max-page-size=16384"
        cargo build --release --target "$rust_target"
    )

    cp -f "$wgpu_src/target/$rust_target/release/libwgpu_native.so" "$native_root/$android_abi/libwgpu_native.so"
    "$strip" --strip-unneeded "$native_root/$android_abi/libwgpu_native.so" || true
    echo "Installed $native_root/$android_abi/libwgpu_native.so"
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
            rust_target="aarch64-linux-android"
            clang_target="aarch64-linux-android"
            ;;
        x86_64)
            rust_target="x86_64-linux-android"
            clang_target="x86_64-linux-android"
            ;;
        *)
            echo "Unsupported ABI: $abi" >&2
            exit 1
            ;;
    esac

    if [[ "$force_build" == "1" || ! -f "$native_root/$abi/libwgpu_native.so" ]]; then
        build_wgpu_cargo "$ndk" "$abi" "$rust_target" "$clang_target"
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
