#!/usr/bin/env python3
"""Builds the player-facing XC zip (Release): Plugins/XC.Core.dll, Plugins/XC.Multiplayer.dll,
Libs/XC.Protocol.dll, Libs/XC.LiteNetLib.dll and an install note. Never includes the test
harness or the sample module.

Usage: python3 tools/scripts/package_release.py [--out /home/CodeProjects/dist]
Needs BeatSaberDir (see AGENTS.md 4.1) for compiling against the game.
"""
import argparse
import os
import subprocess
import sys
import zipfile

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
PLUGINS = ["XC.Core", "XC.Multiplayer"]
LIBS = ["XC.Protocol", "XC.LiteNetLib"]

INSTALL_NOTE = """XC fuer Beat Saber 1.40.8 - Installation
=========================================
Voraussetzungen (BeatMods / BSManager): BSIPA 4.3.6, SiraUtil 3.2.1, BSML 1.12.5, SongCore 3.15.3.

1. Den Inhalt dieses Zips in den Beat-Saber-Ordner entpacken
   (Plugins/ und Libs/ landen neben "Beat Saber.exe").
2. Spiel einmal starten, dann beenden. Es entsteht UserData/XC/XC.Multiplayer.json.
3. In dieser Datei "ServerUrl" auf den XC-Server setzen, z. B. "https://xc.example.org".
4. Im Spiel: Hauptmenue -> Mods -> XC -> Multiplayer.

Version: {version}
"""


def build(project):
    path = os.path.join(REPO, "src", project, f"{project}.csproj")
    result = subprocess.run(["dotnet", "build", path, "-c", "Release", "-p:CopyToPlugins=false", "-v", "q"],
                            capture_output=True, text=True)
    if result.returncode != 0:
        sys.exit(f"Build of {project} failed:\n{result.stdout[-3000:]}")


def output(project, name):
    return os.path.join(REPO, "src", project, "bin", "Release", "net472", name + ".dll")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default="/home/CodeProjects/dist")
    args = parser.parse_args()

    for project in PLUGINS:
        build(project)
    version = open(os.path.join(REPO, "Directory.Build.props")).read().split("<XcVersion>")[1].split("<")[0]
    os.makedirs(args.out, exist_ok=True)
    zip_path = os.path.join(args.out, f"XC-{version}-BeatSaber-1.40.8.zip")
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
        for project in PLUGINS:
            z.write(output(project, project), f"Plugins/{project}.dll")
        for lib in LIBS:
            z.write(output("XC.Core", lib), f"Libs/{lib}.dll")
        z.writestr("XC-INSTALL.txt", INSTALL_NOTE.format(version=version))
    print(zip_path)
    for info in zipfile.ZipFile(zip_path).infolist():
        print(f"  {info.filename} ({info.file_size} bytes)")


if __name__ == "__main__":
    main()
