#!/usr/bin/env python3
"""Fails if one of our C# type names also exists as a GLOBAL-namespace type in the game.

The game defines many types without a namespace (e.g. MultiplayerMenuInstaller,
ResultsViewController). C# resolves such a global type before types imported with
"using", so a same-named type of ours is silently shadowed (AGENTS.md 5.1).

Usage: python3 tools/scripts/check_name_clashes.py [decompiled-dir]
The decompiled game (never in the repo) defaults to /home/CodeProjects/tools/decompiled/1.40.8.
"""
import os
import re
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
GAME_ASSEMBLIES = ("Main", "DataModels", "GameplayCore", "BeatmapCore", "HMUI", "HMLib", "BGNetCore")
TYPE_DECL = re.compile(
    r"^\s*(?:public|internal)?\s*(?:sealed |abstract |static |partial |readonly )*(?:class|interface|enum|struct|record) (\w+)",
    re.M,
)


def global_game_types(decompiled):
    names = set()
    for assembly in GAME_ASSEMBLIES:
        root = os.path.join(decompiled, assembly)
        for dirpath, _, files in os.walk(root):
            for file in files:
                if not file.endswith(".cs"):
                    continue
                with open(os.path.join(dirpath, file), encoding="utf-8", errors="replace") as f:
                    text = f.read()
                if re.search(r"^namespace ", text, re.M):
                    continue  # namespaced types cannot shadow ours
                names.update(TYPE_DECL.findall(text))
    return names


# Nested types of game classes (e.g. AuthenticationToken.Platform, PlayerSaveData.SongSpeed)
# are matched by the simple regex but cannot shadow anything.
NESTED_ONLY = {"Platform", "SongSpeed"}


def our_types():
    found = {}
    # XC.Protocol too: its models are used inside the game client.
    for project in ("src/XC.Protocol", "src/XC.Core", "src/XC.Multiplayer", "src/XC.Voice", "src/XC.Sample", "tools/XC.TestHarness"):
        for dirpath, dirnames, files in os.walk(os.path.join(REPO, project)):
            dirnames[:] = [d for d in dirnames if d not in ("obj", "bin")]
            for file in files:
                if file.endswith(".cs"):
                    path = os.path.join(dirpath, file)
                    with open(path, encoding="utf-8") as f:
                        text = f.read()
                    for name in TYPE_DECL.findall(text):
                        found[name] = os.path.relpath(path, REPO)
    return found


def main():
    decompiled = sys.argv[1] if len(sys.argv) > 1 else "/home/CodeProjects/tools/decompiled/1.40.8"
    if not os.path.isdir(decompiled):
        print(f"Decompiled game not found at {decompiled}; skipping check.")
        return 0
    mine = our_types()
    clashes = sorted((set(mine) & global_game_types(decompiled)) - NESTED_ONLY)
    for name in clashes:
        print(f"CLASH: {name} ({mine[name]}) shadows/is shadowed by the game's global type")
    print("No name clashes." if not clashes else f"{len(clashes)} clash(es).")
    return 1 if clashes else 0


if __name__ == "__main__":
    sys.exit(main())
