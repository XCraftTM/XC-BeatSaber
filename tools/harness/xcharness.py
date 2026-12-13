#!/usr/bin/env python3
"""XC test runner: drives Beat Saber (with the XC.TestHarness plugin) in the
Sealskin gaming container and checks the results. Standard library only.

Usage:
  python3 tools/harness/xcharness.py run scenarios/module-toggle.json [--restart]
  python3 tools/harness/xcharness.py cmd state
  python3 tools/harness/xcharness.py cmd click text=XC
  python3 tools/harness/xcharness.py restart

See docs/test-harness.md.
"""
import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import time
import uuid

GAME_DIR = os.environ.get("XC_GAME_DIR", "/opt/sealskin/storage/admin/xcrafttm/Games/BeatSaber-1.40.8")
CONTAINER_IMAGE = "ghcr.io/xcrafttm/sealskin-gaming:latest"
RUN_SCRIPT = os.environ.get("XC_RUN_SCRIPT", "/config/Games/run-beatsaber.sh")
GAME_UID = 1000
HARNESS_DIR = os.path.join(GAME_DIR, "UserData", "XC.TestHarness")
LOG_FILE = os.path.join(GAME_DIR, "Logs", "_latest.log")
DEFAULT_TIMEOUT_SEC = 15
REPO_DIR = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DEV_SERVER_CONTAINER = "xc-server-dev"

STARTUP_TIMEOUT_SEC = 180
MIN_AVAILABLE_RAM_MB = 3500


class StepFailed(Exception):
    pass


# ---------------------------------------------------------------- container / game

def check_available_memory():
    """Refuses to start Beat Saber if the host has too little free RAM."""
    if not os.path.exists("/proc/meminfo"):
        return
    with open("/proc/meminfo") as f:
        for line in f:
            if line.startswith("MemAvailable:"):
                avail_mb = int(line.split()[1]) // 1024
                if avail_mb < MIN_AVAILABLE_RAM_MB:
                    raise StepFailed(
                        f"Only {avail_mb} MiB RAM available (need at least {MIN_AVAILABLE_RAM_MB} MiB); "
                        "refusing to start Beat Saber to protect the host."
                    )
                return

def container():
    out = subprocess.run(["docker", "ps", "--filter", f"ancestor={CONTAINER_IMAGE}", "--format", "{{.Names}}"],
                         capture_output=True, text=True, check=True).stdout.split()
    if not out:
        raise StepFailed("Sealskin gaming container is not running (start 'Gaming Desktop' in Sealskin).")
    return out[0]


def dexec(args, user="abc", detach=False):
    c = container()
    # Newer Sealskin images run Wayland + Xwayland on :0 with XDG_RUNTIME_DIR=/config/.XDG;
    # older X11 images run on DISPLAY=:1. Detect automatically so both work.
    has_xdg = subprocess.run(["docker", "exec", "-u", user, c, "test", "-d", "/config/.XDG"],
                             capture_output=True).returncode == 0
    cmd = ["docker", "exec", "-u", user, "-e", "HOME=/config"]
    if has_xdg:
        cmd += [
            "-e", "DISPLAY=:0",
            "-e", "XDG_RUNTIME_DIR=/config/.XDG",
            "-e", "WAYLAND_DISPLAY=wayland-0",
            "-e", "PULSE_SERVER=unix:/config/.XDG/pulse/native",
            "-e", "ALSA_CONFIG_PATH=/usr/share/alsa/alsa.conf:/config/.XDG/selkies-alsa.conf",
            "-e", "DBUS_SESSION_BUS_ADDRESS=unix:path=/config/.XDG/bus",
        ]
    else:
        cmd += ["-e", "DISPLAY=:1"]
    if detach:
        cmd.append("-d")
    return subprocess.run(cmd + [c] + args, capture_output=True, text=True)


def steam_logged_on():
    log = "/config/.local/share/Steam/logs/connection_log.txt"
    if dexec(["pgrep", "-f", "steamwebhelper"]).returncode != 0:
        return False
    tail = dexec(["sh", "-c", f"tail -n 40 {log}"]).stdout
    states = re.findall(r"\[(Logged On|Logged Off|Logging On|Connecting|Connected)", tail)
    return bool(states) and states[-1] == "Logged On"


def steam_client_running():
    return dexec(["pgrep", "-f", "steamwebhelper"]).returncode == 0


def ensure_steam():
    if steam_logged_on():
        return
    if steam_client_running():
        # The game only needs the local Steam client (user id, ownership cache). When Steam's
        # servers refuse the logon for a while ("Try another CM", connect-token back-off after
        # many restarts), the client keeps running offline and the game still starts.
        print("Steam client is running but not logged on (offline); continuing.")
        return
    print("Starting Steam ...")
    dexec(["sh", "-c", "steam -silent > /config/Games/steam.log 2>&1"], detach=True)
    deadline = time.time() + 120
    while time.time() < deadline:
        if steam_logged_on():
            print("Steam is logged on.")
            return
        time.sleep(3)
    if steam_client_running():
        print("Steam client started but did not log on within 120 s (offline); continuing.")
        return
    raise StepFailed("Steam did not start within 120 s (QR login needed in the desktop?).")


def game_running():
    return dexec(["pgrep", "-f", "Beat Saber.exe"]).returncode == 0


def stop_game():
    if not game_running():
        return
    print("Stopping Beat Saber ...")
    dexec(["pkill", "-f", "Beat Saber.exe"])
    for _ in range(10):
        time.sleep(0.5)
        if not game_running():
            return
    dexec(["pkill", "-9", "-f", "Beat Saber.exe"])
    time.sleep(2)


# Settings a scenario may change that must not leak into the next one: config key -> value to restore.
SCENARIO_LOCAL_SETTINGS = {
    "RoomDefaults": None,
    "RoomForbiddenMods": None,
    "LiveRankingPosition": "FarLeft",
}


def forget_scenario_settings():
    """Reset settings scenarios change (host room settings, live ranking position) before a fresh game start."""
    path = os.path.join(GAME_DIR, "UserData", "XC", "XC.Multiplayer.json")
    if not os.path.exists(path):
        return
    try:
        with open(path, encoding="utf-8-sig") as f:
            config = json.load(f)
        # A key the config does not have yet takes its default on load, so it needs no reset.
        changed = {key: value for key, value in SCENARIO_LOCAL_SETTINGS.items()
                   if key in config and config[key] != value}
        if not changed:
            return
        config.update(changed)
        with open(path, "w", encoding="utf-8") as f:
            json.dump(config, f, indent=2)
    except OSError:
        pass


def restart_game():
    ensure_steam()
    stop_game()
    forget_scenario_settings()
    check_available_memory()
    clear_dir(os.path.join(HARNESS_DIR, "commands"))
    print("Starting Beat Saber ...")
    dexec(["sh", "-c", f"{RUN_SCRIPT} > /config/Games/beatsaber-run.log 2>&1"], detach=True)
    wait_for_menu(STARTUP_TIMEOUT_SEC)


def safe_contexts():
    """Active contexts, or [] if the game does not answer."""
    try:
        return command("state", timeout=5).get("contexts", [])
    except StepFailed:
        return []


def wait_for_menu(timeout):
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            state = command("state", timeout=5)
            # The XC button appears a moment after the menu context (more mods → later).
            if "menu" in state.get("contexts", []) and "XC" in state.get("buttons", []):
                print("Game is in the main menu.")
                return state
        except StepFailed:
            pass
        time.sleep(2)
    raise StepFailed(f"Game did not reach the main menu within {timeout} s.")


def clear_dir(path):
    if os.path.isdir(path):
        for name in os.listdir(path):
            os.remove(os.path.join(path, name))


# ---------------------------------------------------------------- harness protocol

def command(action, timeout=DEFAULT_TIMEOUT_SEC, **args):
    """Runs one harness command; retries while the game reports a UI transition."""
    deadline = time.time() + timeout
    while True:
        try:
            return command_once(action, max(1, deadline - time.time()), **args)
        except StepFailed as ex:
            if "busy:" not in str(ex) or time.time() > deadline:
                raise
            time.sleep(0.2)


def command_once(action, timeout, **args):
    cmd_dir = os.path.join(HARNESS_DIR, "commands")
    res_dir = os.path.join(HARNESS_DIR, "results")
    if not os.path.isdir(cmd_dir):
        raise StepFailed("Harness folder missing: is the game running with XC.TestHarness?")
    cid = f"{int(time.time() * 1000)}-{uuid.uuid4().hex[:6]}"
    tmp = os.path.join(cmd_dir, cid + ".tmp")
    with open(tmp, "w") as f:
        json.dump({"id": cid, "action": action, "args": args}, f)
    os.chown(tmp, GAME_UID, GAME_UID)
    os.rename(tmp, os.path.join(cmd_dir, cid + ".json"))

    result_path = os.path.join(res_dir, cid + ".json")
    deadline = time.time() + timeout
    while time.time() < deadline:
        if os.path.exists(result_path):
            with open(result_path) as f:
                result = json.load(f)
            os.remove(result_path)
            if not result.get("ok"):
                raise StepFailed(f"{action}: {result.get('error')}")
            return result.get("data") or {}
        time.sleep(0.1)
    pending = os.path.join(cmd_dir, cid + ".json")
    if os.path.exists(pending):
        os.remove(pending)
    raise StepFailed(f"{action}: no answer within {timeout} s (game frozen or not running?)")


class LogWatcher:
    """Reads _latest.log from a remembered offset, so expectations only see new lines."""

    def __init__(self):
        self.offset = os.path.getsize(LOG_FILE) if os.path.exists(LOG_FILE) else 0

    def mark(self):
        self.offset = os.path.getsize(LOG_FILE) if os.path.exists(LOG_FILE) else 0

    def new_text(self):
        if not os.path.exists(LOG_FILE):
            return ""
        if os.path.getsize(LOG_FILE) < self.offset:
            self.offset = 0
        with open(LOG_FILE, encoding="utf-8", errors="replace") as f:
            f.seek(self.offset)
            return f.read()

    def wait_for(self, pattern, timeout):
        regex = re.compile(pattern)
        deadline = time.time() + timeout
        while time.time() < deadline:
            match = regex.search(self.new_text())
            if match:
                return match.group(0)
            time.sleep(0.25)
        raise StepFailed(f"log line /{pattern}/ not seen within {timeout} s")

    def errors(self):
        """ERROR/CRITICAL entries that concern XC. Other mods (BeatSaberPlus, Heck on a
        Noodle map, ...) log their own errors; those do not fail an XC scenario. An entry is
        a run of consecutive error lines (message + stack trace); it counts when it comes
        from an XC log source or mentions XC code."""
        entries, current = [], []
        for line in self.new_text().splitlines():
            if re.search(r"\[(CRITICAL|ERROR) @", line):
                current.append(line)
            elif current:
                entries.append(current)
                current = []
        if current:
            entries.append(current)
        return ["\n  ".join(e[:4]) for e in entries
                if any(re.search(r"\| XC |XC\.(Core|Multiplayer|Voice|Sample|Protocol)", l) for l in e)]


# ---------------------------------------------------------------- expectations

def check_state(state, expect):
    problems = []
    if "context" in expect and expect["context"] not in state.get("contexts", []):
        problems.append(f"context {expect['context']} not active ({state.get('contexts')})")
    for key, field in (("buttons_contain", "buttons"), ("texts_contain", "texts")):
        for wanted in as_list(expect.get(key)):
            if not any(wanted.lower() in item.lower() for item in state.get(field, [])):
                problems.append(f"{field} without '{wanted}'")
    for wanted in as_list(expect.get("top_contains")):
        if wanted not in state.get("top", []):
            problems.append(f"view {wanted} not on top ({state.get('top')})")
    for wanted in as_list(expect.get("flow_contains")):
        if wanted not in state.get("flow", []):
            problems.append(f"flow coordinator {wanted} not active ({state.get('flow')})")
    for unwanted in as_list(expect.get("buttons_not_contain")):
        if any(unwanted.lower() == item.lower() for item in state.get("buttons", [])):
            problems.append(f"buttons still contain '{unwanted}'")
    for unwanted in as_list(expect.get("texts_not_contain")):
        if any(unwanted.lower() in item.lower() for item in state.get("texts", [])):
            problems.append(f"texts still contain '{unwanted}'")
    for pattern in as_list(expect.get("texts_match")):
        if not any(re.search(pattern, item) for item in state.get("texts", [])):
            problems.append(f"no visible text matches /{pattern}/")
    if "toggle" in expect:
        t = expect["toggle"]
        found = [x for x in state.get("toggles", []) if x["label"].lower().startswith(t["label"].lower())]
        if not found:
            problems.append(f"toggle '{t['label']}' not visible")
        elif "on" in t and found[0]["on"] != t["on"]:
            problems.append(f"toggle '{t['label']}' is {found[0]['on']}, expected {t['on']}")
    if "level_result" in expect:
        actual = state.get("lastLevelResult") or {}
        for k, v in expect["level_result"].items():
            if actual.get(k) != v:
                problems.append(f"lastLevelResult.{k} = {actual.get(k)}, expected {v}")
    return problems


def as_list(value):
    if value is None:
        return []
    return value if isinstance(value, list) else [value]


def wait_state(expect, timeout):
    deadline = time.time() + timeout
    problems = ["no state read"]
    while time.time() < deadline:
        problems = check_state(command("state"), expect)
        if not problems:
            return
        time.sleep(0.5)
    raise StepFailed("; ".join(problems))


# ---------------------------------------------------------------- bots / variables

def dev_server_url():
    ip = subprocess.run(["docker", "inspect", DEV_SERVER_CONTAINER, "--format",
                         "{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}"],
                        capture_output=True, text=True).stdout.strip()
    if not ip:
        raise StepFailed(f"dev server container '{DEV_SERVER_CONTAINER}' is not running")
    return f"http://{ip}:5180"


class Bots:
    """XC.FakeClient processes started by a scenario; stopped when it ends."""

    def __init__(self, out_dir):
        self.out_dir = out_dir
        self.processes = []

    def spawn(self, room, count, song_sec, name, extra=None):
        log_path = os.path.join(self.out_dir, f"bots-{name}.log")
        cmd = ["dotnet", "run", "--no-build", "--project", os.path.join(REPO_DIR, "tools", "XC.FakeClient", "XC.FakeClient.csproj"), "--",
               "--http", dev_server_url(), "--bots", str(count), "--song-sec", str(song_sec), "--name", name]
        if room:
            cmd += ["--room", room]
        cmd += [str(x) for x in (extra or [])]
        log_file = open(log_path, "w")
        self.processes.append((subprocess.Popen(cmd, stdout=log_file, stderr=subprocess.STDOUT), log_file))

    def stop(self):
        for process, log_file in self.processes:
            process.terminate()
            try:
                process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                process.kill()
            log_file.close()
        self.processes.clear()


def substitute(value, variables):
    if isinstance(value, str):
        return re.sub(r"\$\{(\w+)\}", lambda m: str(variables.get(m.group(1), m.group(0))), value)
    if isinstance(value, dict):
        return {k: substitute(v, variables) for k, v in value.items()}
    if isinstance(value, list):
        return [substitute(v, variables) for v in value]
    return value


def download_beatsaver_zip(key, out_dir):
    """Downloads a BeatSaver map zip (for bots that need the notes: --note-map)."""
    import urllib.request
    req = urllib.request.Request(f"https://api.beatsaver.com/maps/id/{key}", headers={"User-Agent": "XC-Harness/0.1"})
    url = json.load(urllib.request.urlopen(req, timeout=30))["versions"][0]["downloadURL"]
    path = os.path.join(out_dir, f"{key}.zip")
    with open(path, "wb") as f:
        f.write(urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "XC-Harness/0.1"}), timeout=60).read())
    return path


def make_shared_test_map(key, out_dir, requirements=None, tag="XC share test"):
    """A map that is NOT on BeatSaver (map sharing test): the BeatSaver map `key` with a
    changed Info.dat, so it gets a new SongCore hash. Returns (hash, zip path). Also removes an
    earlier shared copy from the game so it has to be shared again. Mod requirements are
    replaced by `requirements` (default: only those XC accepts from other players)."""
    import hashlib, io, urllib.request, zipfile
    req = urllib.request.Request(f"https://api.beatsaver.com/maps/id/{key}", headers={"User-Agent": "XC-Harness/0.1"})
    meta = json.load(urllib.request.urlopen(req, timeout=30))
    url = meta["versions"][0]["downloadURL"]
    data = urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "XC-Harness/0.1"}), timeout=60).read()
    src = zipfile.ZipFile(io.BytesIO(data))
    files = {n.split("/")[-1]: src.read(n) for n in src.namelist() if not n.endswith("/")}
    info_name = next(n for n in files if n.lower() == "info.dat")
    info = json.loads(files[info_name].decode("utf-8-sig"))
    info["_songSubName"] = (info.get("_songSubName", "") + f" ({tag})").strip()
    allowed = {"chroma", "noodle extensions", "mapping extensions"}
    for beatmap_set in info["_difficultyBeatmapSets"]:
        for beatmap in beatmap_set["_difficultyBeatmaps"]:
            custom = beatmap.get("_customData")
            if custom is not None and "_requirements" in custom:
                custom["_requirements"] = list(requirements) if requirements is not None else \
                    [r for r in custom["_requirements"] if r.lower() in allowed]
    info_text = json.dumps(info, indent=2)
    files[info_name] = info_text.encode("utf-8")
    # SongCore: SHA-1 over the Info.dat text plus every difficulty file in Info.dat order.
    sha = hashlib.sha1(info_text.encode("utf-8"))
    for beatmap_set in info["_difficultyBeatmapSets"]:
        for beatmap in beatmap_set["_difficultyBeatmaps"]:
            if beatmap["_beatmapFilename"] in files:
                sha.update(files[beatmap["_beatmapFilename"]])
    h = sha.hexdigest().upper()
    zip_path = os.path.join(out_dir, f"shared-{h}.zip")
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as out:
        for name, content in files.items():
            out.writestr(name, content)
    shared = os.path.join(GAME_DIR, "Beat Saber_Data", "CustomLevels", f"XC shared {h}")
    if os.path.isdir(shared):
        import shutil
        shutil.rmtree(shared)
    return h, zip_path


def capture(spec, variables, timeout, log=None):
    """Waits until a visible text (or, with "source": "log", a game log line) matches
    spec['regex'] and stores group 1 as spec['var']."""
    regex = re.compile(spec["regex"])
    deadline = time.time() + timeout
    while time.time() < deadline:
        if spec.get("source") == "log":
            if log is not None:
                text = log.new_text()
            elif os.path.exists(LOG_FILE):
                with open(LOG_FILE, encoding="utf-8", errors="replace") as f:
                    text = f.read()
            else:
                text = ""
            matches = regex.findall(text)
            if matches:
                variables[spec["var"]] = matches[-1]
                return matches[-1]
            time.sleep(0.5)
            continue
        for text in command("state").get("texts", []):
            match = regex.search(text)
            if match:
                variables[spec["var"]] = match.group(1)
                return match.group(1)
        time.sleep(0.5)
    raise StepFailed(f"no visible text matches /{spec['regex']}/")


# ---------------------------------------------------------------- scenario runner

def run_step(step, log, out_dir, variables=None, bots=None):
    variables = {} if variables is None else variables
    step = substitute(step, variables)
    if "capture" in step:
        return capture(step["capture"], variables, step.get("timeout", DEFAULT_TIMEOUT_SEC), log)
    if "spawn_bots" in step:
        spec = step["spawn_bots"]
        bots.spawn(spec.get("room"), spec.get("count", 1), spec.get("song_sec", 20), spec.get("name", "Bot"), spec.get("args"))
        return None
    if "capture_bot_log" in step:
        spec = step["capture_bot_log"]
        line = wait_file_regex(os.path.join(out_dir, f"bots-{spec.get('bots', 'Bot')}.log"), spec["regex"],
                               step.get("timeout", DEFAULT_TIMEOUT_SEC))
        variables[spec["var"]] = re.search(spec["regex"], line).group(1)
        return variables[spec["var"]]
    if "capture_avatar_look" in step:
        deadline = time.time() + step.get("timeout", DEFAULT_TIMEOUT_SEC)
        while time.time() < deadline:
            data = command("avatar-look")
            if data.get("ready"):
                variables[step["capture_avatar_look"]] = data["look"]
                return data["look"][:40]
            time.sleep(0.5)
        raise StepFailed("avatar look not ready")
    if "download_map" in step:
        spec = step["download_map"]
        variables[spec.get("var", "mapzip")] = download_beatsaver_zip(spec["key"], out_dir)
        return variables[spec.get("var", "mapzip")]
    if "make_shared_test_map" in step:
        spec = step["make_shared_test_map"]
        h, zip_path = make_shared_test_map(spec.get("key", "43a1f"), out_dir, spec.get("requirements"), spec.get("tag", f"XC share test {int(time.time()) % 100000}"))
        variables[spec.get("var", "hash")] = h
        variables[spec.get("zip_var", "zip")] = zip_path
        return h
    if "delete_custom_level" in step:
        # Removes test downloads so the next run downloads again; only folders starting with the given BeatSaver key.
        key = step["delete_custom_level"]
        if not re.fullmatch(r"[0-9a-f]{3,8}", key):
            raise StepFailed("delete_custom_level needs a BeatSaver key")
        base = os.path.join(GAME_DIR, "Beat Saber_Data", "CustomLevels")
        for entry in os.listdir(base) if os.path.isdir(base) else []:
            if entry.startswith(key + " "):
                shutil.rmtree(os.path.join(base, entry))
        return None
    if "expect_bot_log" in step:
        return wait_file_regex(os.path.join(out_dir, f"bots-{step.get('bots', 'Bot')}.log"), step["expect_bot_log"],
                               step.get("timeout", DEFAULT_TIMEOUT_SEC))
    timeout = step.get("timeout", DEFAULT_TIMEOUT_SEC)
    if "do" in step:
        args = {k: v for k, v in step.items() if k not in ("do", "timeout", "name", "optional")}
        data = command(step["do"], timeout=timeout, **args)
        if step["do"] == "screenshot":
            copy_screenshot(data["path"], out_dir)
        return data
    if "expect_fits" in step:
        return wait_fits(step["expect_fits"], timeout)
    if "expect_log" in step:
        return log.wait_for(step["expect_log"], timeout)
    if "expect" in step:
        return wait_state(step["expect"], timeout)
    if "sleep" in step:
        time.sleep(step["sleep"])
        return None
    if "mark_log" in step:
        log.mark()
        return None
    if step.get("restart"):
        restart_game()
        log.mark()
        return None
    if step.get("expect_no_errors"):
        errors = log.errors()
        if errors:
            raise StepFailed("errors in log:\n  " + "\n  ".join(errors[:10]))
        return None
    raise StepFailed(f"unknown step {step}")


def wait_fits(view_name, timeout):
    """Waits until the visible graphics of view controller `view_name` lie inside its screen."""
    tolerance = 0.5  # UI units; rounded corners and glow sprites bleed a little
    deadline = time.time() + timeout
    problem = f"view {view_name} is not visible"
    while time.time() < deadline:
        for view in command("layout").get("views", []):
            if view["view"] != view_name:
                continue
            spill = {
                "left": view["screenLeft"] - view["contentLeft"],
                "right": view["contentRight"] - view["screenRight"],
                "bottom": view["screenBottom"] - view["contentBottom"],
                "top": view["contentTop"] - view["screenTop"],
            }
            over = {side: round(amount, 1) for side, amount in spill.items() if amount > tolerance}
            if not over:
                return {side: view["content" + side.capitalize()] for side in spill}
            problem = f"{view_name} spills over its screen: {over} (UI units)"
        time.sleep(0.3)
    raise StepFailed(problem)


def wait_file_regex(path, pattern, timeout):
    deadline = time.time() + timeout
    while time.time() < deadline:
        if os.path.exists(path):
            with open(path, errors="replace") as f:
                match = re.search(pattern, f.read())
            if match:
                return match.group(0)
        time.sleep(0.5)
    raise StepFailed(f"/{pattern}/ not found in {os.path.basename(path)} within {timeout} s")


def copy_screenshot(game_path, out_dir):
    # The game reports a Windows path (Z:\config\...); map it to the host folder.
    name = re.split(r"[\\/]", game_path)[-1]
    host_path = os.path.join(HARNESS_DIR, "screenshots", name)
    deadline = time.time() + 10
    while time.time() < deadline and not os.path.exists(host_path):
        time.sleep(0.2)
    if os.path.exists(host_path):
        time.sleep(0.5)  # let Unity finish writing
        shutil.copy(host_path, os.path.join(out_dir, name))


def run_scenario(path, restart, out_root):
    with open(path) as f:
        scenario = json.load(f)
    name = scenario.get("name", os.path.splitext(os.path.basename(path))[0])
    out_dir = os.path.join(out_root, time.strftime("%Y%m%d-%H%M%S") + "-" + name)
    os.makedirs(out_dir, exist_ok=True)
    print(f"== Scenario {name} ({len(scenario['steps'])} steps) -> {out_dir}")

    if restart or not game_running() or "gameplay" in safe_contexts():
        restart_game()
    else:
        wait_for_menu(60)
    log = LogWatcher()
    variables, bots = {}, Bots(out_dir)
    results, failed = [], False
    try:
        for index, step in enumerate(scenario["steps"], 1):
            label = step.get("name") or json.dumps(step, ensure_ascii=False)
            started = time.time()
            try:
                run_step(step, log, out_dir, variables, bots)
                status = "PASS"
            except StepFailed as ex:
                if step.get("optional"):
                    status = f"SKIP: {ex}"   # e.g. "Download" when the song is already there
                else:
                    status, failed = f"FAIL: {ex}", True
            duration = time.time() - started
            mark = "OK " if status == "PASS" else "-- " if status.startswith("SKIP") else "ERR"
            print(f"  {index:2d}. [{mark}] {label} ({duration:.1f}s)"
                  + ("" if status == "PASS" else f"\n      {status}"))
            results.append({"step": index, "label": label, "status": status, "seconds": round(duration, 2)})
            if failed:
                try:
                    command("screenshot", file="failure")
                    copy_screenshot("failure.png", out_dir)
                except StepFailed:
                    pass
                break
    finally:
        bots.stop()
    with open(os.path.join(out_dir, "report.json"), "w") as f:
        json.dump({"scenario": name, "passed": not failed, "variables": variables, "steps": results}, f, indent=2)
    with open(os.path.join(out_dir, "game.log"), "w") as f:
        f.write(log.new_text())
    print(f"== {'PASSED' if not failed else 'FAILED'}: {name}")
    return not failed


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="mode", required=True)
    run = sub.add_parser("run")
    run.add_argument("scenarios", nargs="+")
    run.add_argument("--restart", action="store_true", help="restart the game before every scenario (clean state)")
    run.add_argument("--out", default="/home/CodeProjects/test-runs")
    cmd = sub.add_parser("cmd")
    cmd.add_argument("action")
    cmd.add_argument("args", nargs="*", help="key=value (JSON values allowed)")
    sub.add_parser("restart")
    sub.add_parser("stop")
    a = parser.parse_args()

    try:
        if a.mode == "restart":
            restart_game()
        elif a.mode == "stop":
            stop_game()
        elif a.mode == "cmd":
            args = {}
            for kv in a.args:
                k, v = kv.split("=", 1)
                try:
                    args[k] = json.loads(v)
                except json.JSONDecodeError:
                    args[k] = v
            print(json.dumps(command(a.action, **args), indent=2, ensure_ascii=False))
        else:
            ok = True
            for i, scenario in enumerate(a.scenarios):
                ok = run_scenario(scenario, a.restart, a.out) and ok
            sys.exit(0 if ok else 1)
    except StepFailed as ex:
        print(f"ERROR: {ex}")
        sys.exit(1)


if __name__ == "__main__":
    main()
