#!/usr/bin/env bash
set -euo pipefail

# Builds minimal headless FreeRDP 3 (no X11/Wayland/SDL/FFmpeg/server) and the
# ABI-stable VoxlClient C shim (libvoxl_freerdp.{dylib,so}), copying the runtime
# shared libraries into $OUT_DIR.
#
# Usage: build-freerdp-shim.sh <out_dir> [osx-arch]

OUT_DIR="${1:?output directory required}"
OSX_ARCH="${2:-}"
FREERDP_BRANCH="${FREERDP_BRANCH:-stable-3.0}"
WORK_DIR="${RUNNER_TEMP:-/tmp}/voxl-freerdp-${OSX_ARCH:-native}"
SRC_DIR="$WORK_DIR/src"
BUILD_DIR="$WORK_DIR/freerdp-build"
PREFIX_DIR="$WORK_DIR/prefix"
SHIM_BUILD_DIR="$WORK_DIR/shim-build"
REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"

mkdir -p "$WORK_DIR" "$OUT_DIR"

if [[ ! -d "$SRC_DIR/.git" ]]; then
    git clone --depth 1 --branch "$FREERDP_BRANCH" https://github.com/FreeRDP/FreeRDP.git "$SRC_DIR"
fi

CMAKE_ARGS=(
    -G Ninja
    -DCMAKE_BUILD_TYPE=Release
    -DCMAKE_INSTALL_PREFIX="$PREFIX_DIR"
    -DWITH_CLIENT=OFF
    -DWITH_SERVER=OFF
    -DWITH_SAMPLE=OFF
    -DWITH_MANPAGES=OFF
    -DWITH_X11=OFF
    -DWITH_WAYLAND=OFF
    -DWITH_FFMPEG=OFF
    -DWITH_CUPS=OFF
    -DWITH_PCSC=OFF
    -DWITH_ALSA=OFF
    -DWITH_OSS=OFF
    -DWITH_PULSE=OFF
    -DWITH_JPEG=OFF
    -DWITH_PNG=OFF
    -DWITH_WEBP=OFF
    -DWITH_SWSCALE=OFF
    -DWITH_DSP_FFMPEG=OFF
    -DWITH_CAIRO=OFF
    -DWITH_PKCS11=OFF
    -DWITH_LIBSYSTEMD=OFF
    -DWITH_KRB5=OFF
    -DWITH_OPENSLES=OFF
    -DWITH_FUSE=OFF
    -DWITH_VAAPI=OFF
    -DWITH_OPENH264=OFF
    -DWITH_MBEDTLS=OFF
    -DWITH_URIPARSER=OFF
    -DWITH_JSON_DISABLED=ON
    -DWITH_CHANNELS=OFF
    -DWITH_RDTK=OFF
    -DWITH_WINPR_TOOLS=OFF
    -DWITH_AAD=OFF
    -DWITH_CJSON=OFF
    -DWITH_SDL=OFF
    -DWITH_ICU=OFF
    -DWITH_UNICODE_BUILTIN=ON
    -DWITH_VERBOSE_WINPR_ASSERT=OFF
    -DBUILD_TESTING=OFF
)

if [[ "$(uname -s)" == "Darwin" ]]; then
    OPENSSL_DIR="$(brew --prefix openssl@3 2>/dev/null || brew --prefix openssl)"
    if [[ -n "$OSX_ARCH" ]]; then
        OPENSSL_ARCHS="$(lipo -archs "$OPENSSL_DIR/lib/libssl.3.dylib" 2>/dev/null || true)"
        if [[ "$OPENSSL_ARCHS" != *"$OSX_ARCH"* ]]; then
            # Fallback to alternate Homebrew prefix if present (e.g. /usr/local on Apple Silicon runners)
            for alt in /usr/local/opt/openssl@3 /opt/homebrew/opt/openssl@3; do
                if [[ -f "$alt/lib/libssl.3.dylib" ]] && [[ "$(lipo -archs "$alt/lib/libssl.3.dylib" 2>/dev/null || true)" == *"$OSX_ARCH"* ]]; then
                    OPENSSL_DIR="$alt"
                    OPENSSL_ARCHS="$OSX_ARCH"
                    break
                fi
            done
        fi
        if [[ "$OPENSSL_ARCHS" != *"$OSX_ARCH"* ]]; then
            OSSL_VER="${OPENSSL_VERSION:-3.4.1}"
            OSSL_PREFIX="$WORK_DIR/openssl-prefix"
            OSSL_SRC="$WORK_DIR/openssl-$OSSL_VER"
            if [[ ! -f "$OSSL_PREFIX/lib/libssl.3.dylib" ]]; then
                echo "Building OpenSSL $OSSL_VER for macOS $OSX_ARCH..."
                curl -fL "https://github.com/openssl/openssl/releases/download/openssl-$OSSL_VER/openssl-$OSSL_VER.tar.gz" \
                    -o "$WORK_DIR/openssl.tar.gz"
                rm -rf "$OSSL_SRC"
                tar -xzf "$WORK_DIR/openssl.tar.gz" -C "$WORK_DIR"
                TARGET="darwin64-arm64-cc"
                [[ "$OSX_ARCH" == "x86_64" ]] && TARGET="darwin64-x86_64-cc"
                (cd "$OSSL_SRC" && ./Configure "$TARGET" --prefix="$OSSL_PREFIX" --openssldir="$OSSL_PREFIX/ssl" no-tests no-docs no-apps shared && make -j"$(sysctl -n hw.ncpu)" && make install_sw)
            fi
            OPENSSL_DIR="$OSSL_PREFIX"
        fi
    fi
    CMAKE_ARGS+=(-DOPENSSL_ROOT_DIR="$OPENSSL_DIR" -DCMAKE_INSTALL_NAME_DIR=@rpath)
    if [[ -n "$OSX_ARCH" ]]; then
        CMAKE_ARGS+=(-DCMAKE_OSX_ARCHITECTURES="$OSX_ARCH")
        HOST_ARCH="$(uname -m)"
        if [[ "$OSX_ARCH" != "$HOST_ARCH" ]]; then
            CMAKE_ARGS+=(-DCMAKE_SYSTEM_PROCESSOR="$OSX_ARCH" -DWITH_SIMD=OFF)
        fi
    fi
fi

cmake -S "$SRC_DIR" -B "$BUILD_DIR" "${CMAKE_ARGS[@]}"
cmake --build "$BUILD_DIR" --target install

SHIM_ARGS=(
    -G Ninja
    -DCMAKE_BUILD_TYPE=Release
    -DFREERDP_PREFIX="$PREFIX_DIR"
)
if [[ -n "$OSX_ARCH" ]]; then
    SHIM_ARGS+=(-DCMAKE_OSX_ARCHITECTURES="$OSX_ARCH")
fi

cmake -S "$REPO_ROOT/native/voxl_freerdp" -B "$SHIM_BUILD_DIR" "${SHIM_ARGS[@]}"
cmake --build "$SHIM_BUILD_DIR"

if [[ "$(uname -s)" == "Darwin" ]]; then
    cp -a "$SHIM_BUILD_DIR/libvoxl_freerdp.dylib" "$OUT_DIR/"
    cp -a "$PREFIX_DIR/lib"/libfreerdp3*.dylib "$OUT_DIR/"
    cp -a "$PREFIX_DIR/lib"/libwinpr3*.dylib "$OUT_DIR/"
    if [[ -f "$OPENSSL_DIR/lib/libssl.3.dylib" && -f "$OPENSSL_DIR/lib/libcrypto.3.dylib" ]]; then
        cp -L "$OPENSSL_DIR/lib/libssl.3.dylib" "$OUT_DIR/"
        cp -L "$OPENSSL_DIR/lib/libcrypto.3.dylib" "$OUT_DIR/"
        chmod +w "$OUT_DIR"/lib*.dylib
        install_name_tool -id @rpath/libcrypto.3.dylib "$OUT_DIR/libcrypto.3.dylib"
        install_name_tool -id @rpath/libssl.3.dylib "$OUT_DIR/libssl.3.dylib"
        install_name_tool -change "$OPENSSL_DIR/lib/libcrypto.3.dylib" @rpath/libcrypto.3.dylib "$OUT_DIR/libssl.3.dylib"
        for lib in "$OUT_DIR"/libfreerdp3*.dylib "$OUT_DIR"/libwinpr3*.dylib; do
            [[ -L "$lib" ]] && continue
            install_name_tool -change "$OPENSSL_DIR/lib/libssl.3.dylib" @rpath/libssl.3.dylib "$lib"
            install_name_tool -change "$OPENSSL_DIR/lib/libcrypto.3.dylib" @rpath/libcrypto.3.dylib "$lib"
            install_name_tool -add_rpath @loader_path "$lib" 2>/dev/null || true
        done
    fi
else
    cp -a "$SHIM_BUILD_DIR/libvoxl_freerdp.so" "$OUT_DIR/"
    cp -a "$PREFIX_DIR/lib"/libfreerdp3.so* "$OUT_DIR/" 2>/dev/null || true
    cp -a "$PREFIX_DIR/lib"/libwinpr3.so* "$OUT_DIR/" 2>/dev/null || true
    cp -a "$PREFIX_DIR/lib64"/libfreerdp3.so* "$OUT_DIR/" 2>/dev/null || true
    cp -a "$PREFIX_DIR/lib64"/libwinpr3.so* "$OUT_DIR/" 2>/dev/null || true
fi

ls -lh "$OUT_DIR"/*freerdp* "$OUT_DIR"/*winpr* 2>/dev/null || true
