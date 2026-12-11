#!/usr/bin/env bash
set -euo pipefail

# Toggle Meta Quest 3 keep-awake mode over Wireless ADB.
# Usage: ./quest/keep_awake.sh on|off [QUEST_IP[:PORT]]

MODE="${1:-on}"
TARGET="${2:-192.168.178.51:5555}"
[[ "$TARGET" != *:* ]] && TARGET="${TARGET}:5555"
ADB="${ADB:-/root/Android/Sdk/platform-tools/adb}"

"$ADB" connect "$TARGET" >/dev/null

if [[ "$MODE" == "on" ]]; then
    "$ADB" -s "$TARGET" shell svc power stayon true
    "$ADB" -s "$TARGET" shell settings put system screen_off_timeout 3600000
    "$ADB" -s "$TARGET" shell am broadcast -a com.oculus.vrpowermanager.prox_close >/dev/null 2>&1 || true
    "$ADB" -s "$TARGET" shell am broadcast -a com.oculus.vrpowermanager.automation_disable >/dev/null 2>&1 || true
    echo "Quest keep-awake ENABLED on $TARGET."
elif [[ "$MODE" == "off" ]]; then
    "$ADB" -s "$TARGET" shell svc power stayon false
    "$ADB" -s "$TARGET" shell am broadcast -a com.oculus.vrpowermanager.automation_enable >/dev/null 2>&1 || true
    echo "Quest keep-awake DISABLED (normal sleep restored) on $TARGET."
else
    echo "Usage: $0 on|off [QUEST_IP[:PORT]]" >&2
    exit 1
fi
