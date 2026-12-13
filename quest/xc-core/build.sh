#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

GAME_VERSION="${XC_GAME_VERSION:-1.40.8}"
while [[ $# -gt 0 ]]; do
    case "$1" in
        --game-version)
            GAME_VERSION="$2"
            shift 2
            ;;
        *)
            echo "Unknown argument: $1" >&2
            exit 1
            ;;
    esac
done

if [[ "$GAME_VERSION" == "1.45.3" ]]; then
    QPM_DIR="$SCRIPT_DIR/versions/1.45.3"
    BUILD_DIR="build-1.45.3"
    NDK_GLOB="/root/.local/share/QPM-RS/ndk/29.*"
    NDK_HINT="qpm ndk download 29.0.14206865"
elif [[ "$GAME_VERSION" == "1.40.8" ]]; then
    QPM_DIR="$SCRIPT_DIR"
    BUILD_DIR="build"
    NDK_GLOB="/root/.local/share/QPM-RS/ndk/27.*"
    NDK_HINT="qpm ndk download 27.3.13750724"
else
    echo "ERROR: Unsupported Quest game version '$GAME_VERSION' (expected 1.40.8 or 1.45.3)" >&2
    exit 1
fi

NDK_PATH="${ANDROID_NDK_HOME:-}"
if [[ -z "$NDK_PATH" || ! -d "$NDK_PATH" ]]; then
    NDK_PATH="$(ls -d $NDK_GLOB 2>/dev/null | head -n 1 || true)"
fi
if [[ -z "$NDK_PATH" || ! -d "$NDK_PATH" ]]; then
    NDK_PATH="$(cd "$QPM_DIR" && qpm ndk path 2>/dev/null || true)"
fi
if [[ -z "$NDK_PATH" || ! -d "$NDK_PATH" ]]; then
    echo "ERROR: Required Android NDK not found for Beat Saber $GAME_VERSION. Run: $NDK_HINT" >&2
    exit 1
fi

if [[ ! -d "$QPM_DIR/extern/includes/bs-cordl" ]]; then
    echo "Restoring QPM dependencies in $QPM_DIR..."
    (cd "$QPM_DIR" && qpm restore)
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

# Qounters++ integration (1.40.8 only): build its bridge library first; it gets embedded into
# libxc-core.so. XC_QOUNTERS=0 builds XC without the integration.
QOUNTERS_BRIDGE_SO=""
if [[ "$GAME_VERSION" == "1.40.8" && "${XC_QOUNTERS:-1}" != "0" ]]; then
    XC_BUILD_JOBS="$JOBS" "$SCRIPT_DIR/../xc-qounters/build.sh"
    QOUNTERS_BRIDGE_SO="$SCRIPT_DIR/../xc-qounters/build/libxc-qounters.so"
fi

echo "Building XC Quest for Beat Saber $GAME_VERSION (NDK: $NDK_PATH, build dir: $BUILD_DIR)..."

cmake -G Ninja -B "$BUILD_DIR" \
    -DCMAKE_BUILD_TYPE=RelWithDebInfo \
    -DCMAKE_ANDROID_NDK="$NDK_PATH" \
    -DANDROID_NDK="$NDK_PATH" \
    -DXC_GAME_VERSION="$GAME_VERSION" \
    -DXC_QPM_DIR="$QPM_DIR" \
    -DXC_QOUNTERS_BRIDGE_SO="$QOUNTERS_BRIDGE_SO"

cmake --build "$BUILD_DIR" -j "$JOBS"

ls -lh "$BUILD_DIR/libxc-core.so" "$BUILD_DIR/debug/libxc-core.so"
