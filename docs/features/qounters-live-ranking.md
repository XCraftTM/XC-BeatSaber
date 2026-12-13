# Feature: Live Ranking as a Qounters++ Counter (Quest)

> **Status: verified on a Quest 3 with the dev harness** (results in §7); adding the template in the Qounters++ editor by hand is not yet confirmed. Quest `1.40.8` with Qounters++ `1.1.5`. Not on Quest `1.45.3`: Qounters++ has no release for that game version (qpackages lists `1.1.0`–`1.1.5`, all for `1.40.8`). The PC counterpart is the Counters+ `XC Live` counter (`docs/features/multiplayer-client.md`, item 7).

---

## 1. Behavior

- XC registers a text source and a template named **XC Live Ranking** with [Qounters++](https://github.com/Metalit/Qounters) when that mod is installed. XC does not depend on it: without Qounters++ nothing changes and the live ranking stays the floating panel (setting *Live ranking*).
- In the Qounters++ editor (Mod Settings → Qounters++), the player adds the ranking with the template **XC Live Ranking** (pick an anchor, *Create*) or by choosing the text source **XC Live Ranking** on any text counter. Position, size, colour and alignment are then Qounters++ settings, per preset, like every other counter. The template creates one text of size `7`, aligned so that it grows away from the track (right-aligned on the left anchor, left-aligned on the right one, centred on the others).
- The text is the same as on the floating panel and on PC: header `XC Live`, then one line per participant with rank, name, score, accuracy and combo, best score first, own line highlighted.
- In the Qounters++ editor the counter shows a sample ranking (three made-up players), so it can be placed without playing a round.
- During an XC multiplayer round, a counter with this source replaces the floating panel for that level. The panel comes back whenever no such counter is shown: Qounters++ disabled, the active preset has no XC counter, the game's HUD is off (*No HUD*), or Qounters++ is switched off for Noodle/Chroma maps.
- Outside of an XC round (solo play) the counter is empty.
- While spectating, the ranking stays on the floating panel and the counter is empty: the panel travels with the spectator view, the HUD of the local platform does not.

## 2. Config

None in XC. Qounters++ stores the counter in its own config (`Qounters++.json`, per preset) with `TextSource: "XC Live Ranking"`. The source has no options. The name is part of the user's presets and must not be renamed.

## 3. Packets, Server

None. The counter shows what the floating panel shows (`RoomSnapshot` live scores, local score from the game).

## 4. Architecture

```
libxc-core.so                                  libxc-qounters.so (embedded, loaded on demand)
  QountersIntegration::attach()  ── dlopen ──►   xc_qounters_attach(host, bridge)
    finds Qounters++ 1.1.5 (Scotland2)             Qounters::Sources::RegisterText("XC Live Ranking")
    unpacks the bridge to <files>/xc-core/         MetaCore::Events::RegisterEvent("xc-core", 0)
  MultiplayerBridge                                Qounters::Events::RegisterToEvent(Text, …, event)
    qountersLiveRankingText(preview) ◄── host ──   Qounters::API::RegisterTemplate("XC", "XC Live Ranking")
    updateLiveLeaderboardHud() ── bridge ──────►   liveRankingChanged() → MetaCore::Events::Broadcast
```

- **Why a second library.** Using the Qounters++ API means linking against `libqountersplusplus.so` and `libmetacore.so`; a library with those link dependencies does not load without them. So the API calls live in `quest/xc-qounters` (`libxc-qounters.so`, an ordinary QPM project with the real Qounters++ headers), and `libxc-core.so` keeps its dependency list. Scotland2 opens every file in `libs/` and `mods/` at start-up, so the bridge cannot be shipped there either: it would be reported as a failed load on every headset without Qounters++. It is embedded in `libxc-core.so` as data (`qounters_bridge_blob.S`) instead, which also keeps the two files from ever being of different builds.
- **Loading** (`quest/xc-core/src/quest/qounters_integration.cpp`, from `late_load`): look for `libqountersplusplus.so` among the objects Scotland2 loaded and read its version; continue only for a version listed in `kVerifiedQountersVersions`; write the embedded bridge to `<game files dir>/xc-core/libxc-qounters.so` (skipped when that exact file is already there; `/sdcard` is `noexec`, the files directory is where Scotland2 loads mods from too); `dlopen` it; call `xc_qounters_attach`. Every failure is logged as `XC.Multiplayer/Qounters disabled: <reason>` and leaves XC as it is without Qounters++.
- **Version gate.** The bridge passes Qounters++ structs by value (`Options::Group`) and writes into its registries. A different Qounters++ version may lay those out differently, and nothing at run time could tell. Only versions the bridge was built against and that were tested on a headset are accepted; any other is refused with a log line.
- **Interface** (`quest/xc-qounters/shared/xc/qounters/bridge_api.h`): plain C, two structs of function pointers and one exported function. Host → bridge: `liveRankingChanged`, `copyTemplateGroupJson`. Bridge → host: `copyLiveRankingText(buffer, capacity, preview)`, `log`. Everything runs on the Unity main thread.
- **Refresh.** Qounters++ re-evaluates a source when a MetaCore event it is registered to fires. The bridge registers its own event (`"xc-core"`, `0`) and broadcasts it when XC says the ranking changed; XC compares the text every 250 ms during a level (the refresh of the floating panel) and only reports real changes. Nothing is evaluated per frame.
- **Panel hand-over.** The first time Qounters++ asks for the text during a round (it does so when it creates the counter), `MultiplayerBridge::qountersLiveRankingText` marks the level as "ranking shown by Qounters++" and removes the floating panel; `createLiveScoreboard` does not create one while the mark is set. The mark is cleared with the rest of the level's objects (`cleanupGameplayObjects`). The order in which XC and Qounters++ set up the level therefore does not matter.
- **Text.** `xc::multiplayer::formatLiveRanking` (`quest/xc-multiplayer/src/live_ranking.cpp`) builds the text for both displays; host-tested in `test_multiplayer.cpp`.

## 5. Build

- `quest/xc-core/build.sh --game-version 1.40.8` first runs `quest/xc-qounters/build.sh` and passes the result to CMake (`XC_QOUNTERS_BRIDGE_SO`). `XC_QOUNTERS=0` builds XC without the integration (the loader is then compiled to no-ops, as on `1.45.3`).
- qpackages lists a broken download link for every Qounters++ release (`…/releases/download/v/libqountersplusplus.so`, missing the version), so `qpm restore` cannot fetch the library. `quest/xc-qounters/build.sh` downloads the `v1.1.5` release file, checks its SHA-256 and places it in QPM's cache before restoring. The file is byte-identical to the one installed on the test headset.
- Dependencies of the bridge: see `docs/version-matrix.md`.
- The repository contains no Qounters++ or MetaCore source. The bridge is compiled against the headers QPM restores (the `shared/` API Qounters++ publishes for custom counter mods, see its README) and links against the installed library at run time.

## 6. On Update

- New Qounters++ version: bump `quest/xc-qounters/qpm.json` and `build.sh` (version, checksum), rebuild, run the test steps below on a headset, then add the version to `kVerifiedQountersVersions` and `docs/version-matrix.md`.
- Qounters++ for Quest `1.45.3`: add a QPM profile for the bridge with that game's dependencies and lift the `1.40.8` condition in `quest/xc-core/build.sh`.

## 7. Test Steps

Automated (host): `bash tools/scripts/test_quest_native.sh` (ranking text).

On a headset (dev harness, `docs/test-harness.md`):

1. `./quest/test_harness.sh qounters` → `attached=1 … status="attached (Qounters++ 1.1.5)"`; `XC.Multiplayer.log` has `Live ranking registered with Qounters++ 1.1.5`.
2. `./quest/test_harness.sh qounters template 0` → the counter group the template adds, as JSON.
3. With that group in the active Qounters++ preset: start a round against a bot → the HUD shows the ranking, `qounters` reports `showsRanking=1 panel=0`, the log has `Live ranking shown as Qounters++ counter`.
4. Without the group: same round → floating panel as before, `showsRanking=0 panel=1`.

5. With the group present, spectate a running round (`spectate`) → the floating panel is used: `showsRanking=0 panel=1`.

By hand (Erik): Mod Settings → Qounters++ → add counter → **XC Live Ranking** → *Create*; the sample ranking appears and can be dragged; save, play a round.

**Results (2026-12-13, Quest 3, `1.40.8_7379`, Qounters++ `1.1.5`, production server, one FakeClient bot):** steps 1–5 passed. The counter's rows followed the bot's score, the floating panel was absent while the counter was shown and came back for the round without the group and while spectating; the state was reset after every level (`showsRanking=0 panel=0`). `XC.Multiplayer.log` had no error or warning. The group was placed in the active preset by editing `Qounters++.json` with the JSON from step 2; the click path through the Qounters++ editor (template list, anchor dropdown, *Create*, the source's options text) cannot be driven by the harness and is **not tested**. *No HUD* was not tested either. The template's font size was raised from 7 to 10 after the first run: at 7 the rows were hard to read next to the other counters.
