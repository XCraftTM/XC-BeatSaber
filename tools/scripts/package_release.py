#!/usr/bin/env python3
"""Builds the player-facing XC zip (Release): Plugins/XC.Core.dll, Plugins/XC.Multiplayer.dll,
Plugins/XC.Voice.dll, Libs/XC.Protocol.dll, Libs/Native/xc_enet.dll, Libs/Concentus.dll
(plus net472 System.* shims) and an install note. Never includes the test harness or the sample module.

Usage: python3 tools/scripts/package_release.py [--out /home/CodeProjects/dist]
Needs BeatSaberDir (see AGENTS.md 4.1) for compiling against the game.
"""
import argparse
import os
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
PLUGINS = ["XC.Core", "XC.Multiplayer", "XC.Voice"]
LIBS = [
    ("XC.Core", "XC.Protocol"),
    ("XC.Voice", "Concentus"),
    ("XC.Voice", "System.Memory"),
    ("XC.Voice", "System.Buffers"),
    ("XC.Voice", "System.Numerics.Vectors"),
    ("XC.Voice", "System.Runtime.CompilerServices.Unsafe"),
]
NATIVE_LIBS = [
    ("XC.Core", "xc_enet"),
]

INSTALL_NOTE = """XC for Beat Saber 1.40.8 - Installation
========================================
Requirements (BeatMods / BSManager): BSIPA 4.3.6, SiraUtil 3.2.1, BSML 1.12.5, SongCore 3.15.3.

1. Extract the contents of this archive into your Beat Saber folder
   (Plugins/ and Libs/ go next to "Beat Saber.exe").
2. Launch Beat Saber: XC connects to https://xcbsmp.xcrafttm.dev by default.
   To use a custom server, open Main Menu -> Mods -> XC -> Multiplayer (gear icon)
   (or edit "ServerUrl" in UserData/XC/XC.Multiplayer.json).
3. Optional for Voice Chat: Mods -> XC -> Voice Chat (gear icon) -> set Lobby Code & Server
   (or choose "Multiplayer only" / "Auto switch" mode).
4. To play, click "Online" in the main menu (or Mods -> XC -> Multiplayer).

Version: {version}
"""


def build(project):
    path = os.path.join(REPO, "src", project, f"{project}.csproj")
    result = subprocess.run(["dotnet", "build", path, "-c", "Release", "-p:CopyToPlugins=false", "-v", "q"],
                            capture_output=True, text=True)
    if result.returncode != 0:
        combined = (result.stdout + "\n" + result.stderr).strip()
        sys.exit(f"Build of {project} failed:\n{combined[-3000:]}")


def output(project, name):
    return os.path.join(REPO, "src", project, "bin", "Release", "net472", name + ".dll")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default="/home/CodeProjects/dist")
    args = parser.parse_args()

    for project in PLUGINS:
        build(project)
    tree = ET.parse(os.path.join(REPO, "Directory.Build.props"))
    version_elem = tree.find(".//XcVersion")
    if version_elem is None or not version_elem.text:
        sys.exit("Could not read <XcVersion> from Directory.Build.props")
    version = version_elem.text.strip()
    os.makedirs(args.out, exist_ok=True)
    zip_path = os.path.join(args.out, f"XC-{version}-BeatSaber-1.40.8.zip")
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
        for project in PLUGINS:
            z.write(output(project, project), f"Plugins/{project}.dll")
        for project, lib in LIBS:
            z.write(output(project, lib), f"Libs/{lib}.dll")
        for project, lib in NATIVE_LIBS:
            z.write(output(project, lib), f"Libs/Native/{lib}.dll")
        z.writestr("XC-INSTALL.txt", INSTALL_NOTE.format(version=version))
    print(zip_path)
    with zipfile.ZipFile(zip_path) as z:
        for info in z.infolist():
            print(f"  {info.filename} ({info.file_size} bytes)")


if __name__ == "__main__":
    main()
