#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

NDK_PATH="${ANDROID_NDK_HOME:-$(qpm ndk path 2>/dev/null || true)}"
if [[ -z "$NDK_PATH" || ! -d "$NDK_PATH" ]]; then
    NDK_PATH="$(ls -d /root/.local/share/QPM-RS/ndk/27.* 2>/dev/null | head -n 1 || true)"
fi
if [[ -z "$NDK_PATH" || ! -d "$NDK_PATH" ]]; then
    echo "ERROR: Android NDK 27 not found. Run: qpm ndk download 27.3.13750724" >&2
    exit 1
fi

if [[ ! -d extern/includes/bs-cordl ]]; then
    echo "Restoring QPM dependencies..."
    qpm restore
fi

OPUS_DIR="$SCRIPT_DIR/../_deps/opus-1.5.2"
if [[ ! -f "$OPUS_DIR/CMakeLists.txt" ]]; then
    echo "Fetching Opus 1.5.2 source into quest/_deps/..."
    mkdir -p "$SCRIPT_DIR/../_deps"
    curl -fsSL https://downloads.xiph.org/releases/opus/opus-1.5.2.tar.gz -o /tmp/opus-1.5.2.tar.gz
    tar -xzf /tmp/opus-1.5.2.tar.gz -C "$SCRIPT_DIR/../_deps/"
    rm -f /tmp/opus-1.5.2.tar.gz
fi

# Cap parallel compile jobs to protect homelab RAM/CPU.
JOBS="${XC_BUILD_JOBS:-4}"

cmake -G Ninja -B build \
    -DCMAKE_BUILD_TYPE=RelWithDebInfo \
    -DCMAKE_ANDROID_NDK="$NDK_PATH" \
    -DANDROID_NDK="$NDK_PATH"

cmake --build build -j "$JOBS"

ls -lh build/libxc-core.so build/debug/libxc-core.so
