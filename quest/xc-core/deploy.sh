#!/usr/bin/env bash
set -euo pipefail

# Deploy libxc-core.so to Meta Quest 3 over Wireless ADB and optionally restart Beat Saber.
# Usage: ./deploy.sh [QUEST_IP[:PORT]] [--restart]

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ADB="${ADB:-/root/Android/Sdk/platform-tools/adb}"
TARGET="${1:-192.168.178.51:5555}"
[[ "$TARGET" != *:* ]] && TARGET="${TARGET}:5555"
RESTART="${2:-}"

SO_PATH="$SCRIPT_DIR/build/libxc-core.so"
if [[ ! -f "$SO_PATH" ]]; then
    echo "ERROR: $SO_PATH not found. Run ./build.sh first." >&2
    exit 1
fi

"$ADB" connect "$TARGET" >/dev/null
"$ADB" -s "$TARGET" shell "rm -f /sdcard/ModData/com.beatgames.beatsaber/Modloader/early_mods/libxc-core.so /sdcard/ModData/com.beatgames.beatsaber/libxc-core.so.bak"
"$ADB" -s "$TARGET" push "$SO_PATH" /sdcard/ModData/com.beatgames.beatsaber/Modloader/mods/libxc-core.so

if [[ "$RESTART" == "--restart" ]]; then
    "$ADB" -s "$TARGET" shell am force-stop com.beatgames.beatsaber
    sleep 1
    "$ADB" -s "$TARGET" shell am start -n com.beatgames.beatsaber/com.unity3d.player.UnityPlayerActivity >/dev/null 2>&1
    sleep 1
    "$ADB" -s "$TARGET" shell input keyevent KEYCODE_WAKEUP >/dev/null 2>&1 || true
    "$ADB" -s "$TARGET" shell am broadcast -a com.oculus.vrpowermanager.prox_close >/dev/null 2>&1 || true
    echo "Deployed and restarted Beat Saber on $TARGET."
else
    echo "Deployed libxc-core.so to $TARGET (mods)."
fi
