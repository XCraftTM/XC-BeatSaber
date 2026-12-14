#!/usr/bin/env python3
"""Builds the player-facing XC zip (Release): Plugins/XC.Core.dll, Plugins/XC.Multiplayer.dll,
Plugins/XC.Voice.dll, Libs/XC.Protocol.dll, Libs/Native/xc_enet.dll, Libs/Concentus.dll
(plus net472 System.* shims) and an install note. Never includes the test harness or the sample module.

Usage:
  python3 tools/scripts/package_release.py [--game-version 1.40.8|1.44.1] [--bs-dir <path>] [--out /home/CodeProjects/dist]
Needs BeatSaberDir (see AGENTS.md 4.1) for compiling against the game.
"""
import argparse
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
PLUGINS = ["XC.Core", "XC.Multiplayer", "XC.Voice", "XC.Gamepad"]
LIBS = [
    ("XC.Core", "XC.Protocol"),
    ("XC.Core", "XC.UI"),
    ("XC.Voice", "Concentus"),
    ("XC.Voice", "System.Memory"),
    ("XC.Voice", "System.Buffers"),
    ("XC.Voice", "System.Numerics.Vectors"),
    ("XC.Voice", "System.Runtime.CompilerServices.Unsafe"),
]
NATIVE_LIBS = [
    ("XC.Core", "xc_enet"),
]

REQUIREMENTS = {
    "1.40.8": "BSIPA 4.3.6, SiraUtil 3.2.1, BSML 1.12.5, SongCore 3.15.3",
    "1.44.1": "BSIPA 4.3.7, SiraUtil 3.3.1, BSML 1.14.1, SongCore 3.16.0",
}

DEFAULT_BS_DIRS = {
    "1.44.1": "/home/CodeProjects/BeatSaber-1.44.1",
}

INSTALL_NOTE = """XC for Beat Saber {game_version} - Installation
========================================
Requirements (BeatMods / BSManager): {requirements}.

1. Extract the contents of this archive into your Beat Saber folder
   (Plugins/ and Libs/ go next to "Beat Saber.exe").
2. Launch Beat Saber: XC connects to https://xcbsmp.xcrafttm.dev by default.
   To use a custom server, open Main Menu -> Mods -> XC -> Multiplayer (gear icon)
   (or edit "ServerUrl" in UserData/XC/XC.Multiplayer.json).
3. Optional for Voice Chat: Mods -> XC -> Voice Chat (gear icon) -> set Lobby Code & Server
   (or choose "Multiplayer only" / "Auto switch" mode).
4. Optional for Gamepad / No-VR play: launch Beat Saber without a VR headset to activate
   XC Gamepad automatically (configure under Mods -> XC -> Gamepad).
5. To play, click "Online" in the main menu (or Mods -> XC -> Multiplayer).

Version: {version}
"""


def build(project, game_version, bs_dir):
    path = os.path.join(REPO, "src", project, f"{project}.csproj")
    cmd = [
        "dotnet", "build", path, "-c", "Release",
        f"-p:GameVersion={game_version}",
        "-p:CopyToPlugins=false",
        "--no-incremental",
        "-v", "q",
    ]
    if bs_dir:
        cmd.append(f"-p:BeatSaberDir={bs_dir}")
    result = subprocess.run(cmd, capture_output=True, text=True)
    if result.returncode != 0:
        combined = (result.stdout + "\n" + result.stderr).strip()
        sys.exit(f"Build of {project} ({game_version}) failed:\n{combined[-3000:]}")


def output(project, name):
    return os.path.join(REPO, "src", project, "bin", "Release", "net472", name + ".dll")


def verify_multiplayer_counters(dll_path):
    """Fail packaging if manifest.json advertises CountersPlusLiveCounter without compiling it."""
    data = open(dll_path, "rb").read()
    m = re.search(rb'\{\s*"\$schema"[\s\S]*?"id"\s*:\s*"XC\.Multiplayer"[\s\S]*?\n\}', data)
    if not m:
        sys.exit(f"Could not locate embedded XC.Multiplayer manifest.json in {dll_path}")
    try:
        manifest = json.loads(m.group(0).decode("utf-8"))
    except Exception as exc:
        sys.exit(f"Embedded XC.Multiplayer manifest.json in {dll_path} is invalid JSON: {exc}")
    features = manifest.get("features") or {}
    if "CountersPlus.CustomCounter" in features:
        if b"BasicCustomCounter" not in data or b"CounterInit" not in data:
            sys.exit(
                f"{dll_path} advertises CountersPlus.CustomCounter in manifest.json, "
                "but CountersPlusLiveCounter was NOT compiled in (missing Counters+.dll at build time)! "
                "This would crash Zenject on gameplay scene load when Counters+ is installed."
            )
        print("  Counters+ custom counter: INCLUDED and verified in XC.Multiplayer.dll")
    else:
        print("  Counters+ custom counter: stripped cleanly from manifest.json (Counters+.dll not in BeatSaberDir)")


def caret_range_admits(range_text, version):
    """BSIPA (Hive.Versioning) caret ranges: ^0.2.0 admits 0.2.x only, ^1.2.0 admits 1.x >= 1.2.0."""
    if not range_text.startswith("^"):
        return False
    low = tuple(int(part) for part in range_text[1:].split("."))
    have = tuple(int(part) for part in version.split("."))
    if have < low:
        return False
    if low[0] > 0:
        return have[0] == low[0]
    if low[1] > 0:
        return have[:2] == low[:2]
    return have == low


def verify_manifest_versions(version):
    """Each plugin carries its version in its own manifest.json; a stale one, or a stale
    XC.Core range, makes BSIPA refuse to load the module."""
    for project in PLUGINS:
        path = os.path.join(REPO, "src", project, "manifest.json")
        with open(path, "r", encoding="utf-8") as f:
            manifest = json.load(f)
        if manifest["version"] != version:
            sys.exit(f"{path} has version {manifest['version']}, Directory.Build.props has {version}.")
        core_range = manifest.get("dependsOn", {}).get("XC.Core")
        if core_range is not None and not caret_range_admits(core_range, version):
            sys.exit(f"{path} depends on XC.Core {core_range}, which does not admit {version}.")


def read_xc_version():
    tree = ET.parse(os.path.join(REPO, "Directory.Build.props"))
    version_elem = tree.find(".//XcVersion")
    if version_elem is None or not version_elem.text:
        sys.exit("Could not read <XcVersion> from Directory.Build.props")
    return version_elem.text.strip()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default="/home/CodeProjects/dist")
    parser.add_argument("--game-version", default="1.40.8", choices=sorted(REQUIREMENTS.keys()))
    parser.add_argument("--bs-dir", default=None)
    args = parser.parse_args()

    bs_dir = args.bs_dir or DEFAULT_BS_DIRS.get(args.game_version)
    if bs_dir and not os.path.isdir(bs_dir):
        bs_dir = None

    version = read_xc_version()
    verify_manifest_versions(version)
    for project in PLUGINS:
        build(project, args.game_version, bs_dir)
    verify_multiplayer_counters(output("XC.Multiplayer", "XC.Multiplayer"))
    os.makedirs(args.out, exist_ok=True)
    zip_path = os.path.join(args.out, f"XC-{version}-BeatSaber-{args.game_version}.zip")
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
        for project in PLUGINS:
            z.write(output(project, project), f"Plugins/{project}.dll")
        for project, lib in LIBS:
            z.write(output(project, lib), f"Libs/{lib}.dll")
        for project, lib in NATIVE_LIBS:
            z.write(output(project, lib), f"Libs/Native/{lib}.dll")
        z.writestr(
            "XC-INSTALL.txt",
            INSTALL_NOTE.format(
                version=version,
                game_version=args.game_version,
                requirements=REQUIREMENTS[args.game_version],
            ),
        )
    print(zip_path)
    with zipfile.ZipFile(zip_path) as z:
        for info in z.infolist():
            print(f"  {info.filename} ({info.file_size} bytes)")


if __name__ == "__main__":
    main()
