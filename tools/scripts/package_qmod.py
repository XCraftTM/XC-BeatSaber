#!/usr/bin/env python3
"""Builds and validates the Meta Quest Scotland2 .qmod package for XC (Beat Saber 1.40.8 or 1.45.3).

Bundles:
  - mod.json (rendered from quest/xc-core[/versions/<gv>]/mod.template.json with <XcVersion>)
  - cover.png (quest/xc-core/cover.png)
  - libxc-core.so (lateModFiles -> Scotland2 mods/, NEVER early_mods/)
  - libzip.so (libraryFiles -> bundled C dependency without an upstream .qmod)

Cross-checks every DT_NEEDED ELF entry of libxc-core.so against Android system libs,
Scotland2 (libsl2.so), declared QMod dependencies in qpm.shared.json, and libraryFiles
so a package with a missing runtime shared library can never be emitted.

Usage:
  python3 tools/scripts/package_qmod.py [--game-version 1.40.8|1.45.3] [--out /home/CodeProjects/dist] [--skip-build]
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
QUEST_CORE = os.path.join(REPO, "quest", "xc-core")

ANDROID_SYSTEM_LIBS = {
    "libc.so",
    "libm.so",
    "libdl.so",
    "liblog.so",
    "libz.so",
    "libaaudio.so",
    "libOpenSLES.so",
    "libandroid.so",
    "libsl2.so",  # Scotland2 modloader itself
}

# Optional Qounters++ bridge (docs/features/qounters-live-ranking.md), embedded in libxc-core.so.
QOUNTERS_BRIDGE = os.path.join(REPO, "quest", "xc-qounters")

VERSION_PROFILES = {
    "1.40.8": {
        "qpm_dir": QUEST_CORE,
        "build_dir": os.path.join(QUEST_CORE, "build"),
        "template": os.path.join(QUEST_CORE, "mod.template.json"),
        "qounters_bridge": True,
    },
    "1.45.3": {
        "qpm_dir": os.path.join(QUEST_CORE, "versions", "1.45.3"),
        "build_dir": os.path.join(QUEST_CORE, "build-1.45.3"),
        "template": os.path.join(QUEST_CORE, "versions", "1.45.3", "mod.template.json"),
    },
}


def read_xc_version():
    tree = ET.parse(os.path.join(REPO, "Directory.Build.props"))
    elem = tree.find(".//XcVersion")
    if elem is None or not elem.text:
        sys.exit("Could not read <XcVersion> from Directory.Build.props")
    return elem.text.strip()


def verify_quest_version_sources(qpm_dir, version):
    """The Quest binary takes its version from qpm.json (via the generated qpm_defines.cmake),
    not from Directory.Build.props. Refuse to package when they disagree."""
    with open(os.path.join(qpm_dir, "qpm.json"), "r", encoding="utf-8") as f:
        qpm_version = json.load(f)["info"]["version"]
    if qpm_version != version:
        sys.exit(f"{qpm_dir}/qpm.json has version {qpm_version}, Directory.Build.props has {version}.")
    defines_path = os.path.join(qpm_dir, "qpm_defines.cmake")
    with open(defines_path, "r", encoding="utf-8") as f:
        defines = f.read()
    if f'set(MOD_VERSION "{version}")' not in defines:
        sys.exit(f"{defines_path} does not set MOD_VERSION to {version}; run `qpm restore` in {qpm_dir}.")


def verify_binary_version(binary_path, version):
    """The hub footer text ("XC v<version> (Quest ...") is compiled into the binary."""
    with open(binary_path, "rb") as f:
        if f"XC v{version} (Quest".encode() not in f.read():
            sys.exit(f"{binary_path} was not built as version {version}; rebuild without --skip-build.")


def verify_qounters_bridge(binary_path, version):
    """The 1.40.8 binary carries the Qounters++ bridge. Refuse to package a binary that was
    built without it (XC_QOUNTERS=0) or with another build of it than the one on disk."""
    with open(os.path.join(QOUNTERS_BRIDGE, "qpm.json"), "r", encoding="utf-8") as f:
        bridge_version = json.load(f)["info"]["version"]
    if bridge_version != version:
        sys.exit(f"{QOUNTERS_BRIDGE}/qpm.json has version {bridge_version}, Directory.Build.props has {version}.")
    bridge_path = os.path.join(QOUNTERS_BRIDGE, "build", "libxc-qounters.so")
    if not os.path.isfile(bridge_path):
        sys.exit(f"Missing Qounters++ bridge: {bridge_path}; rebuild without --skip-build.")
    with open(bridge_path, "rb") as f:
        bridge = f.read()
    with open(binary_path, "rb") as f:
        if bridge not in f.read():
            sys.exit(f"{binary_path} does not embed {bridge_path}; rebuild without --skip-build.")


def run_build(game_version):
    env = os.environ.copy()
    env.setdefault("XC_BUILD_JOBS", "4")
    res = subprocess.run(
        [os.path.join(QUEST_CORE, "build.sh"), "--game-version", game_version],
        cwd=QUEST_CORE,
        env=env,
    )
    if res.returncode != 0:
        sys.exit(f"Quest build ({game_version}) failed with exit code {res.returncode}")


def read_elf_needed(so_path):
    res = subprocess.run(["readelf", "-d", so_path], capture_output=True, text=True)
    if res.returncode != 0:
        sys.exit(f"readelf failed on {so_path}: {res.stderr.strip()}")
    needed = []
    for line in res.stdout.splitlines():
        m = re.search(r"\(NEEDED\)\s+Shared library:\s+\[([^\]]+)\]", line)
        if m:
            needed.append(m.group(1))
    return needed


def load_qpm_so_map(qpm_dir):
    shared_path = os.path.join(qpm_dir, "qpm.shared.json")
    with open(shared_path, "r", encoding="utf-8") as f:
        data = json.load(f)
    id_to_so = {}
    for entry in data.get("restoredDependencies", []):
        dep = entry.get("dependency", {})
        dep_id = dep.get("id")
        so_name = dep.get("additionalData", {}).get("overrideSoName")
        if dep_id and so_name:
            id_to_so[dep_id] = so_name
    return id_to_so


def verify_dependencies(so_path, mod_json, qpm_dir):
    needed = read_elf_needed(so_path)
    qpm_so_map = load_qpm_so_map(qpm_dir)

    provided = set(ANDROID_SYSTEM_LIBS)
    provided.update(mod_json.get("libraryFiles", []))
    for dep in mod_json.get("dependencies", []):
        dep_id = dep.get("id")
        if dep_id in qpm_so_map:
            provided.add(qpm_so_map[dep_id])

    missing = [lib for lib in needed if lib not in provided]
    if missing:
        sys.exit(
            f"ERROR: {os.path.basename(so_path)} has DT_NEEDED libs not covered by "
            f"mod.json dependencies or libraryFiles: {', '.join(missing)}"
        )

    if mod_json.get("modFiles"):
        sys.exit("ERROR: modFiles must stay empty — libxc-core.so must load via lateModFiles (mods/) for Quest stability.")
    if "libxc-core.so" not in mod_json.get("lateModFiles", []):
        sys.exit("ERROR: libxc-core.so missing from lateModFiles.")

    return needed


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--game-version", choices=sorted(VERSION_PROFILES.keys()), default="1.40.8")
    parser.add_argument("--out", default="/home/CodeProjects/dist")
    parser.add_argument("--skip-build", action="store_true")
    args = parser.parse_args()

    profile = VERSION_PROFILES[args.game_version]
    qpm_dir = profile["qpm_dir"]
    build_dir = profile["build_dir"]
    template_path = profile["template"]

    version = read_xc_version()
    verify_quest_version_sources(qpm_dir, version)

    if not args.skip_build:
        run_build(args.game_version)

    binary_path = os.path.join(build_dir, "libxc-core.so")
    if not os.path.isfile(binary_path):
        sys.exit(f"Missing built binary: {binary_path}")
    verify_binary_version(binary_path, version)
    if profile.get("qounters_bridge"):
        verify_qounters_bridge(binary_path, version)

    with open(template_path, "r", encoding="utf-8") as f:
        rendered = (
            f.read()
            .replace("${mod_id}", "xc-core")
            .replace("${mod_name}", "XC")
            .replace("${version}", version)
            .replace("${binary}", "libxc-core.so")
        )
    mod_json = json.loads(rendered)
    needed = verify_dependencies(binary_path, mod_json, qpm_dir)

    # Resolve all bundled files before writing archive.
    bundle = [("libxc-core.so", binary_path)]
    for lib_name in mod_json.get("libraryFiles", []):
        lib_path = os.path.realpath(os.path.join(qpm_dir, "extern", "libs", lib_name))
        if not os.path.isfile(lib_path):
            sys.exit(f"Missing bundled libraryFile '{lib_name}' at {lib_path}")
        bundle.append((lib_name, lib_path))

    cover_name = mod_json.get("coverImage")
    if cover_name:
        cover_path = os.path.join(QUEST_CORE, cover_name)
        if not os.path.isfile(cover_path):
            sys.exit(f"Missing coverImage '{cover_name}' at {cover_path}")
        bundle.append((cover_name, cover_path))

    os.makedirs(args.out, exist_ok=True)
    qmod_path = os.path.join(args.out, f"XC-{version}-Quest-{args.game_version}.qmod")
    with zipfile.ZipFile(qmod_path, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("mod.json", json.dumps(mod_json, indent=2) + "\n")
        for arc_name, src_path in bundle:
            z.write(src_path, arc_name)

    print(qmod_path)
    with zipfile.ZipFile(qmod_path, "r") as z:
        parsed = json.loads(z.read("mod.json").decode("utf-8"))
        print(
            f"  mod.json OK (id={parsed['id']}, v={parsed['version']}, "
            f"target={parsed['packageVersion']}, deps={len(parsed['dependencies'])})"
        )
        print(f"  DT_NEEDED OK: {', '.join(needed)}")
        for info in z.infolist():
            print(f"  {info.filename} ({info.file_size} bytes, compressed {info.compress_size} bytes)")


if __name__ == "__main__":
    main()
