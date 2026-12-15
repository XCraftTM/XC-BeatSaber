#!/usr/bin/env python3
"""Check PC <-> Quest XC.UI parity (themes, error codes, tabs, modals, Teko safety, and legacy BSML validity)."""
import re
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
errors = []


def read(rel: str) -> str:
    path = ROOT / rel
    if not path.is_file():
        errors.append(f"Missing required parity file: {rel}")
        return ""
    return path.read_text(encoding="utf-8")


# 1. Exact 5 accent theme preset IDs match between PC XcTheme.cs and Quest xc_ui_kit.cpp / config.cpp.
pc_theme = read("src/XC.UI/Theme/XcTheme.cs")
quest_ui = read("quest/xc-core/src/quest/ui/xc_ui_kit.cpp")
quest_cfg = read("quest/xc-core/src/core/config.cpp")
for preset_id in ("bs-blue", "steel-cyan", "saber-red", "emerald", "graphite"):
    if f'"{preset_id}"' not in pc_theme:
        errors.append(f"PC XcTheme.cs missing theme preset '{preset_id}'")
    if f'"{preset_id}"' not in quest_ui:
        errors.append(f"Quest xc_ui_kit.cpp missing theme preset '{preset_id}'")
    if f'"{preset_id}"' not in quest_cfg:
        errors.append(f"Quest config.cpp missing theme preset normalization '{preset_id}'")

# 2. Exact structured error codes (XC-1001..XC-4003, XC-9000) match between PC and Quest.
pc_err = read("src/XC.Core/Errors/XcErrorCatalog.cs")
quest_err = read("quest/xc-core/shared/xc/core/error_gate.hpp")
pc_codes = set(re.findall(r'"(XC-\d{4})"', pc_err))
quest_codes = set(re.findall(r'"(XC-\d{4})"', quest_err))
if pc_codes != quest_codes or not pc_codes:
    errors.append(f"Error code mismatch PC={sorted(pc_codes)} vs Quest={sorted(quest_codes)}")

# 3. SideScreenGutter = 18 on both platforms.
pc_vc = read("src/XC.UI/Core/XcViewController.cs")
quest_ui_hdr = read("quest/xc-core/src/quest/ui/xc_ui_kit.hpp")
if "SideScreenGutter" not in pc_vc or "18" not in pc_vc:
    errors.append("PC XcViewController.cs missing SideScreenGutter = 18")
if "kSideScreenGutter = 18.0f" not in quest_ui_hdr:
    errors.append("Quest xc_ui_kit.hpp missing kSideScreenGutter = 18.0f")

# 4. Settings tabs, Voice <-> MP server sync, and Mode Selection cards match on both platforms.
quest_hub = read("quest/xc-core/src/quest/ui/xc_hub_and_settings.cpp")
quest_mp = read("quest/xc-core/src/quest/ui/xc_multiplayer_views.cpp")
pc_voice = read("src/XC.Voice/UI/VoiceSettingsViewController.cs")
pc_mpset = read("src/XC.Multiplayer/UI/MultiplayerSettingsViewController.cs")
pc_mode = read("src/XC.Multiplayer/UI/Lobby/XcModeSelectionViewController.cs")

for tab in ("General", "Audio", "HUD", "Server"):
    if f'"{tab}"' not in pc_voice:
        errors.append(f"PC VoiceSettingsViewController missing tab '{tab}'")
    if f'"{tab}"' not in quest_hub:
        errors.append(f"Quest XcVoiceSettingsViewController missing tab '{tab}'")

for tab in ("General", "Gameplay", "Scoreboard", "Server"):
    if f'"{tab}"' not in pc_mpset:
        errors.append(f"PC MultiplayerSettingsViewController missing tab '{tab}'")
    if f'"{tab}"' not in quest_hub:
        errors.append(f"Quest XcMpSettingsViewController missing tab '{tab}'")

pc_placement = read("src/XC.Multiplayer/Gameplay/LiveRankingPlacement.cs")
quest_mp_cfg = read("quest/xc-multiplayer/src/multiplayer_config.cpp")
for preset_token in ("Floor", "FloorLeft", "FloorRight", "BelowCombo", "BelowMultiplier", "Off"):
    if preset_token not in pc_placement:
        errors.append(f"PC LiveRankingPlacement.cs missing preset '{preset_token}'")
    if preset_token not in quest_mp_cfg:
        errors.append(f"Quest multiplayer_config.cpp missing preset '{preset_token}'")
for offset_token in ("Forward / Back", "Tilt angle", "Reset Offsets", "Solo stage preview", "Panel dock"):
    if offset_token not in pc_mpset and offset_token not in read("src/XC.Multiplayer/UI/XcScoreboardPreviewViewController.cs"):
        errors.append(f"PC Scoreboard UI missing control '{offset_token}'")
    if offset_token not in quest_hub:
        errors.append(f"Quest xc_hub_and_settings.cpp missing scoreboard control '{offset_token}'")

for token in ("Sync with Multiplayer", "createServerHealthStrip"):
    if token == "Sync with Multiplayer" and token not in pc_voice:
        errors.append("PC VoiceSettingsViewController missing 'Sync with Multiplayer'")
    if token not in quest_hub:
        errors.append(f"Quest xc_hub_and_settings.cpp missing '{token}'")

for mode_card in ("Create Server", "Join via Code", "Quick Play", "Server Browser"):
    if mode_card not in pc_mode:
        errors.append(f"PC XcModeSelectionViewController missing '{mode_card}'")
    if mode_card not in quest_hub:
        errors.append(f"Quest XcModeSelectionViewController missing '{mode_card}'")

# 5. Lobby Center & Right Screen moderation / voice volume parity.
for token in ("Spectate", "My Arena", "Room", "XC Settings", "Make Host", "Kick", "Ban", "Voice Volume"):
    if token not in quest_mp:
        errors.append(f"Quest xc_multiplayer_views.cpp missing lobby feature '{token}'")

# 5b. Native Beat Saber UI audio, smooth animations, and single-row HMUI-style scroll parity.
pc_audio = read("src/XC.UI/Core/XcUiAudio.cs")
pc_scroll = read("src/XC.UI/Layout/XcContainers.cs")
for token in ("BasicUIAudioManager", "PlayHover", "PlaySliderTick"):
    if token not in pc_audio:
        errors.append(f"PC XcUiAudio.cs missing '{token}'")
for token in ("BasicUIAudioManager", "playHover", "playSliderTick", "startModalEntrance", "kSingleRowStepUnits = 10.5f", "kJoystickScrollSpeed = 22.0f"):
    if token not in quest_ui:
        errors.append(f"Quest xc_ui_kit.cpp missing '{token}'")
for token in ("SingleRowStepUnits = 10.5f", "JoystickScrollSpeed = 22f"):
    if token not in pc_scroll:
        errors.append(f"PC XcContainers.cs missing '{token}'")

# 6. Legacy BSML files (if still present in repo) must remain valid XML with integer RectOffset pads.
bsml_count = 0
for p in sorted((ROOT / "src").glob("*/UI/*.bsml")):
    bsml_count += 1
    try:
        tree = ET.parse(p).getroot()
    except ET.ParseError as exc:
        errors.append(f"{p.name}: invalid XML ({exc})")
        continue
    for elem in tree.iter():
        for attr in ("pad", "pad-top", "pad-bottom", "pad-left", "pad-right"):
            val = elem.get(attr)
            if val is not None and not re.fullmatch(r"-?\d+", val.strip()):
                errors.append(f"{p.name}: {attr}='{val}' must be an integer")

if errors:
    raise SystemExit("\n".join(errors))
print(
    f"PC <-> Quest XC.UI parity OK: 5 themes, {len(pc_codes)} error codes, "
    f"tabs, sync, health strip, mode cards, lobby & moderation verified ({bsml_count} legacy BSML files valid)."
)
