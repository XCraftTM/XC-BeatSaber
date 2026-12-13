#!/usr/bin/env bash
# Builds libxc-qounters.so, the Qounters++ bridge that quest/xc-core/build.sh embeds into
# libxc-core.so (Beat Saber Quest 1.40.8 only; Qounters++ has no build for 1.45.3).
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

# The Qounters++ release the bridge is built against. Keep in step with qpm.json,
# kVerifiedQountersVersions in quest/xc-core/src/quest/qounters_integration.cpp and
# docs/version-matrix.md.
QOUNTERS_VERSION="1.1.5"
QOUNTERS_SO_URL="https://github.com/Metalit/Qounters/releases/download/v${QOUNTERS_VERSION}/libqountersplusplus.so"
QOUNTERS_SO_SHA256="61548670ef60110e5de894f97090b9079867fd15b653452d390fd8d9d162123c"

NDK_PATH="${ANDROID_NDK_HOME:-}"
if [[ -z "$NDK_PATH" || ! -d "$NDK_PATH" ]]; then
    NDK_PATH="$(ls -d /root/.local/share/QPM-RS/ndk/27.* 2>/dev/null | head -n 1 || true)"
fi
if [[ -z "$NDK_PATH" || ! -d "$NDK_PATH" ]]; then
    NDK_PATH="$(qpm ndk path 2>/dev/null || true)"
fi
if [[ -z "$NDK_PATH" || ! -d "$NDK_PATH" ]]; then
    echo "ERROR: Android NDK r27 not found. Run: qpm ndk download 27.3.13750724" >&2
    exit 1
fi

if [[ ! -d extern/includes/qounters++ ]]; then
    # qpackages.com lists a download link without the version for every Qounters++ release
    # (".../releases/download/v/libqountersplusplus.so", a 404), so QPM cannot fetch the
    # library itself. Put the release file into QPM's cache first; restore then finds it.
    QPM_CACHE="$(qpm config cache path 2>/dev/null | sed 's/\x1b\[[0-9;]*m//g' | grep -o '/[^ ]*' | head -n 1 || true)"
    QPM_CACHE="${QPM_CACHE:-$HOME/.local/share/QPM-RS/cache}"
    CACHED_SO="$QPM_CACHE/qounters++/$QOUNTERS_VERSION/lib/libqountersplusplus.so"
    if [[ ! -f "$CACHED_SO" ]]; then
        echo "Fetching Qounters++ $QOUNTERS_VERSION into the QPM cache..."
        mkdir -p "$(dirname "$CACHED_SO")"
        curl -fsSL --retry 3 "$QOUNTERS_SO_URL" -o "$CACHED_SO.download"
        echo "$QOUNTERS_SO_SHA256  $CACHED_SO.download" | sha256sum -c -
        mv "$CACHED_SO.download" "$CACHED_SO"
    fi
    echo "Restoring QPM dependencies in $SCRIPT_DIR..."
    qpm restore
fi

cmake -G Ninja -B build \
    -DCMAKE_BUILD_TYPE=RelWithDebInfo \
    -DCMAKE_ANDROID_NDK="$NDK_PATH" \
    -DANDROID_NDK="$NDK_PATH"

cmake --build build -j "${XC_BUILD_JOBS:-4}"

ls -lh build/libxc-qounters.so build/debug/libxc-qounters.so
