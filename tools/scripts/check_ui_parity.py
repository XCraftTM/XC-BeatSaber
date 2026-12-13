#!/usr/bin/env python3
"""Check BSML structure and shared controls without Unity or a headset."""
import re
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
QUEST_UI = ROOT / "quest/xc-core/src/quest/ui"
pc = {p.stem: ET.parse(p).getroot() for p in (ROOT / "src").glob("*/UI/*.bsml")}
quest = {}
for path in QUEST_UI.glob("*.cpp"):
    for name, template in re.findall(r'(\w+)\s*=\s*R"xml\((.*?)\)xml";', path.read_text(), re.S):
        try:
            quest[name] = ET.fromstring(template)
        except ET.ParseError as error:
            raise SystemExit(f"{path.name} {name}: {error}")

errors = []


def check_layout(view, template, alignment):
    for name, root in ((view, pc[view]), (template, quest[template])):
        if root.get("child-align") != alignment:
            errors.append(f"{name} expected {alignment}")


for view, template in [
    ("ModuleListView", "kModuleListBsml"),
    ("VoiceSettingsView", "kVoiceSettingsBsml"),
    ("MultiplayerSettingsView", "kMpSettingsBsml"),
    ("RoomSettingsView", "kRoomSettingsBsml"),
    ("StatusView", "kConnectingBsml"),
]:
    check_layout(view, template, "MiddleCenter")

# Native lobby inserts are anchored relative to existing game controls.
check_layout("LobbyMultiplayerTabView", "kLeftTabBsml", "UpperCenter")
check_layout("LobbyControlsView", "kLobbyStatusBarBsml", "UpperCenter")
check_layout("LobbyIconBarView", "kTitleQuickBarBsml", "MiddleLeft")
for name in ("kLobbyCenterBsml", "kResultsBsml", "kServerBrowserBsml", "kHostPlayerModalBsml"):
    if quest[name].get("child-align") != "MiddleCenter":
        errors.append(f"{name} expected MiddleCenter")


def labels(tree):
    return {element.get("text") for element in tree.iter() if element.get("text")}


# Quest creates the tabbed settings in C++ and the panel buttons in BSML.
source = (QUEST_UI / "xc_hub_and_settings.cpp").read_text()
voice, mp = source.split("XcVoiceSettingsViewController::DidActivate(", 1)[1].split(
    "XcMpSettingsViewController::DidActivate(", 1)
for view, template, body, platform_only, expected_tabs in [
    ("VoiceSettingsView", "kVoiceSettingsBsml", voice, {"Microphone", "Grant Mic"},
     ["General", "Audio", "HUD", "Server"]),
    ("MultiplayerSettingsView", "kMpSettingsBsml", mp, set(),
     ["General", "Gameplay", "Server"]),
]:
    shared = {e.get("text") for e in pc[view].iter()
              if e.tag.endswith("-setting") or e.tag == "button"}
    native = set(re.findall(r'Create\w+\(\s*\w+,\s*"([^"]+)"', body))
    native.update(e.get("text") for e in quest[template].iter("button"))
    aliases = {"Port (blank = default)": "Port"}
    native = {aliases.get(s, s) for s in native}
    for label in sorted((shared ^ native) - platform_only):
        errors.append(f"{view}: {label} only on {'PC' if label in shared else 'Quest'}")
    for slider in pc[view].iter("slider-setting"):
        label = slider.get("text")
        bounds = re.search(r'CreateSliderSetting\(\s*\w+,\s*"' + re.escape(label) +
                           r'",\s*([\d.]+)f?,[^,]+,\s*([\d.]+)f?,\s*([\d.]+)f?,', body)
        if not bounds or list(map(float, bounds.groups())) != [
                float(slider.get(key)) for key in ("increment", "min", "max")]:
            errors.append(f"{view}: check Quest range and step for {label}")
    for tab in expected_tabs:
        if f'"{tab}"' not in body:
            errors.append(f"{view}: missing Quest tab '{tab}'")
    if pc[view].find(".//text-segments[@id='tabs']") is None:
        errors.append(f"{view}: missing PC segmented tab bar")
    if quest[template].find(".//horizontal[@tags]") is None:
        errors.append(f"{template}: missing Quest segmented tab bar container")

for modal, confirm in [(pc["PlayerInfoModalView"], "on-click='confirm-action'"),
                       (quest["kHostPlayerModalBsml"], "tags='hm-btn-confirm'")]:
    for label in {"Make Host", "Kick", "Ban", "Close"} - labels(modal):
        errors.append(f"Missing player action {label}")
    if modal.find(f".//button[@{confirm}]") is None:
        errors.append(f"Missing confirmation {confirm}")

# PC BSML LayoutGroupHandler parses pad / pad-* as integers (Unity RectOffset).
for view, tree in pc.items():
    for elem in tree.iter():
        for attr in ("pad", "pad-top", "pad-bottom", "pad-left", "pad-right"):
            val = elem.get(attr)
            if val is not None and not re.fullmatch(r"-?\d+", val.strip()):
                errors.append(f"{view}: {attr}='{val}' must be an integer for PC BSML")

if errors:
    raise SystemExit("\n".join(errors))
print(f"{len(pc)} PC and {len(quest)} Quest templates parsed. Layout, settings and moderation checks passed.")
