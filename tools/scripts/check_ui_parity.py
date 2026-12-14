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


def check_top_anchored_page(view, template):
    """XC pages fill the screen and stack from the top edge, right below the title bar."""
    check_layout(view, template, "UpperCenter")
    for name, root in ((view, pc[view]), (template, quest[template])):
        if root.get("vertical-fit") != "Unconstrained":
            errors.append(f"{name} must fill the screen (vertical-fit='Unconstrained')")
        if root.get("pref-height") or root.get("ignore-layout"):
            errors.append(f"{name} must not use a fixed height or leave the layout")
        for elem in root.iter():
            if elem.get("ignore-layout") or elem.get("anchor-pos-y"):
                errors.append(f"{name}: <{elem.tag}> floats outside the page layout")


def panel_width(root, attr, value):
    panel = root.find(f".//vertical[@{attr}='{value}']")
    return panel.get("pref-width") if panel is not None else None


for view, template in [
    ("ModuleListView", "kModuleListBsml"),
    ("VoiceSettingsView", "kVoiceSettingsBsml"),
    ("MultiplayerSettingsView", "kMpSettingsBsml"),
]:
    check_top_anchored_page(view, template)

# Both settings pages share one panel width on both platforms.
SETTINGS_PANEL_WIDTH = "100"
for view, template, tag in [
    ("VoiceSettingsView", "kVoiceSettingsBsml", "voice-tab-content"),
    ("MultiplayerSettingsView", "kMpSettingsBsml", "mpset-tab-content"),
]:
    widths = (panel_width(pc[view], "id", "tab-content"), panel_width(quest[template], "tags", tag))
    if widths != (SETTINGS_PANEL_WIDTH, SETTINGS_PANEL_WIDTH):
        errors.append(f"{view}: settings panel width {widths}, expected {SETTINGS_PANEL_WIDTH} on PC and Quest")

# PC-only XC.Gamepad settings page still follows the exact same top-anchored 100-unit XC settings layout.
if "GamepadSettingsView" in pc:
    gp = pc["GamepadSettingsView"]
    if gp.get("child-align") != "UpperCenter" or gp.get("vertical-fit") != "Unconstrained":
        errors.append("GamepadSettingsView must be top-anchored (UpperCenter, vertical-fit='Unconstrained')")
    if panel_width(gp, "id", "tab-content") != SETTINGS_PANEL_WIDTH:
        errors.append(f"GamepadSettingsView: settings panel width expected {SETTINGS_PANEL_WIDTH}")
    if gp.find(".//text-segments[@id='tabs']") is None:
        errors.append("GamepadSettingsView: missing PC segmented tab bar")

for view, template in [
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
    native = set(re.findall(r'[Cc]reate\w+\(\s*\w+,\s*"([^"]+)"', body))
    native.update(e.get("text") for e in quest[template].iter("button"))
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
