#!/usr/bin/env bash
set -euo pipefail

ADB="${ADB:-/root/Android/Sdk/platform-tools/adb}"
SERIAL="${XC_QUEST_SERIAL:-192.168.178.51:5555}"
CMD_PATH="/sdcard/ModData/com.beatgames.beatsaber/XC_TestCmd.txt"
RES_PATH="/sdcard/ModData/com.beatgames.beatsaber/XC_TestResult.txt"
SHOT_DIR="/sdcard/ModData/com.beatgames.beatsaber/XC_Shots"

if [ $# -lt 1 ]; then
    echo "Usage: $0 <command...>  (e.g. open_xc | open_mp | create_room | select_first_song | start_round | pause | resume | quit_level | state | snap <view> <name> | pull <localDir>)"
    exit 1
fi

if [ "$1" = "pull" ]; then
    OUT_DIR="${2:-/tmp/xc_quest_shots}"
    mkdir -p "$OUT_DIR"
    "$ADB" -s "$SERIAL" pull "$SHOT_DIR/." "$OUT_DIR/"
    ls -la "$OUT_DIR"
    exit 0
fi

CMD_LINE="$*"
"$ADB" -s "$SERIAL" shell "rm -f '$RES_PATH' && printf '%s\n' '$CMD_LINE' > '${CMD_PATH}.tmp' && mv '${CMD_PATH}.tmp' '$CMD_PATH'"

for _ in $(seq 1 30); do
    if "$ADB" -s "$SERIAL" shell "[ -f '$RES_PATH' ]" 2>/dev/null; then
        "$ADB" -s "$SERIAL" shell "cat '$RES_PATH'"
        exit 0
    fi
    sleep 0.2
done

echo "TIMEOUT waiting for harness response to: $CMD_LINE" >&2
exit 1
