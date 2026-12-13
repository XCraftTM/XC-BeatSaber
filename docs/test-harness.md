# Test Harness (Automated In-Game Tests)

> **Development only.** Never ship `XC.TestHarness.dll` to players.

This harness enables running in-game tests unattended, e.g., via Claude Code on the homelab.

## Architecture
```
tools/harness/xcharness.py  ──writes──►  <Game>/UserData/XC.TestHarness/commands/<id>.json
         ▲                                              │  (Plugin polls every 100 ms, Unity main thread)
         └──────────reads───────────  results/<id>.json ◄┘
                                      screenshots/*.png, Logs/_latest.log
```
- **Plugin** `tools/XC.TestHarness` (BSIPA, net472): executes commands and tracks active Zenject contexts (`menu`, `gameplay`).
- **Runner** `tools/harness/xcharness.py` (Python, standard library only): starts Steam and the game in the Sealskin container if needed, executes scenarios, and writes reports to `/home/CodeProjects/test-runs/<timestamp>-<name>/` (`report.json`, `game.log`, screenshots).
- UI actions automatically wait until no menu animation is running (response `busy`, runner retries). A human cannot click during an animation, and HMUI ignores certain actions while transitioning.
- File-based instead of networked: the game folder is mounted as a container volume, so no port is needed.

## Commands (Plugin)
| Action | Arguments | Result |
|---|---|---|
| `state` | – | `contexts`, active `flow` coordinators, visible `buttons`, `toggles` (`label`, `on`), `texts`, `lastLevelResult` |
| `click` | `text`, optional `index` | clicks the visible button with this exact text (case-insensitive). Icon buttons without text are named `hint:<tooltip>`; `text` `hint:Prefix` matches the start of the tooltip |
| `toggle` | `label`, `value` | sets the visible toggle whose label starts with `label` |
| `screenshot` | `file`, optional `yaw`/`pitch` (degrees) | saves a PNG under `screenshots/` (Unity `ScreenCapture`); with `yaw`/`pitch`, rotates the camera for one frame (side view of avatars and lanes) |
| `log` | `text` | writes `[MARK] text` to the game log |
| `pause` | – | pauses the running level (`PauseController.Pause()`) |
| `set-string` | `label`, `value` | fills a BSML text field as if typed via the keyboard |
| `select-cell` | `text` | selects the list row whose text contains `text` (scrolls to it in BSML lists) |
| `set-input` | `value` | writes into the visible native game input field (e.g., vanilla server code entry) and triggers the change event |
| `select-level` | `levelId` | selects a level in the visible vanilla song browser |
| `click-cell-button` | `text`, `field` | clicks the button in private field `field` inside the visible table row matching `text` (e.g., `_useBeatmapButton` in the vanilla player list) |
| `avatar-look` | – | returns the local game avatar look as `hash:hex;…` (asynchronous: initially `ready=false`, then the value) |
| `set-setting` | `label`, `value` | sets a BSML list or numeric setting by its label (`"Round robin"`, `"2"`) |
| `select-segment` | `text` | selects the segment with this text (e.g., difficulty tabs) just like a click |
| `back` | – | presses the Back button (invokes the active FlowCoordinator's handler) |
| `layout` | optional `name` | without arguments: every active view controller with its `screen`, the screen rectangle (`screenLeft/Right/Bottom/Top`) and the bounds of its visible content (`contentLeft/Right/Bottom/Top`, clipped by `RectMask2D` scroll viewports, in the view controller's UI units). With `name=<GameObject>`: the rect chain of that object up to its view controller. Use it to measure a layout instead of judging it from a screenshot |
| `start-level` | `levelId`, `characteristic` (Standard), `difficulty` (Normal), `startTimeSec`, `noFail` (true) | launches a solo level just like song selection (game-hooks H2); the result is stored in `state.lastLevelResult` |

## Scenarios
JSON files under `tools/harness/scenarios/`. Steps:
| Step | Meaning |
|---|---|
| `{"do": "<action>", …args}` | execute command (`name` = label in the report) |
| `{"expect": {…}, "timeout": s}` | poll `state` until all conditions match: `context`, `buttons_contain`, `texts_contain`, `texts_match` (regex), `texts_not_contain`, `flow_contains` (active FlowCoordinator), `top_contains` (top view controller of a flow), `toggle {label,on}`, `level_result {…}` |
| `{"expect_fits": "<ViewControllerType>", "timeout": s}` | polls `layout` until the named view controller is active and all of its visible content lies inside its screen (0.5 UI units tolerance). Every XC page gets one, so content can never grow into the title bar or off a side screen unnoticed |
| `{"expect_log": "regex", "timeout": s}` | waits for a log line **after** the last marker |
| `{"mark_log": true}` | sets the log marker to "now" |
| `{"expect_no_errors": true}` | asserts no `ERROR`/`CRITICAL` entries since the marker involving XC (XC log source or XC in stack trace); errors from other mods do not count |
| `{"capture": {"regex": "…(x)…", "var": "name"}}` | waits for visible text (with `"source": "log"`: a line in the game log, last match wins) and saves capture group 1 as `${name}` |
| `{"spawn_bots": {"room": "${code}", "count": 2, "song_sec": 60}}` | starts `XC.FakeClient` bots against the dev server (`xc-server-dev`), log `bots-<name>.log` |
| `{"expect_bot_log": "regex"}` | waits for a line in the bot log |
| `{"capture_bot_log": {"bots": "Host", "regex": "…(x)…", "var": "code"}}` | reads a value from the bot log (e.g., the room code when a bot is host) |
| `{"make_shared_test_map": {"key": "43a1f", "var": "hash", "zip_var": "zip"}}` | builds a zip from a BeatSaver map with a brand-new hash (not on BeatSaver) and removes older shared copies in the game; mod requirements are trimmed to allowed ones (`"requirements": [...]` sets them explicitly), and every run gets a fresh hash |
| `{"download_map": {"key": "43a1f", "var": "mapzip"}}` | downloads a BeatSaver zip for bots (`--note-map`) |
| `{"delete_custom_level": "43a1f"}` | deletes `CustomLevels/<key> (…)` in the test game (BeatSaver keys only) |
| `{"sleep": s}` / `{"restart": true}` | wait / restart the game |
| `"optional": true` (on any step) | failures are reported as `SKIP` instead of aborting (e.g., *Download* when the song is already installed) |

## Usage
```bash
python3 tools/harness/xcharness.py run tools/harness/scenarios/*.json --restart   # full regression (~5 min)
python3 tools/harness/xcharness.py run tools/harness/scenarios/module-toggle.json --restart
python3 tools/harness/xcharness.py cmd state
python3 tools/harness/xcharness.py cmd click text=XC
python3 tools/harness/xcharness.py restart
python3 tools/harness/xcharness.py stop
```
A restart (`--restart` or `restart`) resets the settings scenarios change in `UserData/XC/XC.Multiplayer.json` (remembered room settings, blocked mods, `LiveRankingPosition`), so one scenario's choice never reaches the next.
Prerequisites: Sealskin "Gaming Desktop" is running and Steam is signed in inside it (the runner starts Steam itself, though a fresh QR login requires a human). If the Steam client is running but cannot log on (for example "Logged In Elsewhere"), the runner continues: the game starts fine against an offline client. Game plugins are built directly into the container's game folder via `dotnet build` (see AGENTS.md 4.2b).

## Scenario Overview
| File | Verifies | Last Run |
|---|---|---|
| `mp-rules.json` | #5: bots report IntroSkip, host forbids it → bots flagged + unready, server rejects Ready; lift rule → bots ready again | ✅ 2026-11-25 |
| `mp-round.json` | Multiplayer MVP: create room, 2 bots join, pick song, all ready, lobby countdown (Back locked), READY/SET/GO in level, synchronized start (song held → released), exit level, results, zero errors | ✅ 2026-11-25 |
| `mp-jump-in.json` | #4 + #6: two bots are already playing, game joins via code, hears lobby music at the round position, and jumps in mid-song (Practice start, released at the shared position) | ✅ 2026-11-25 |
| `mp-avatars.json` | Phase 5: bots send poses and the game's real avatar look; vanilla avatars appear in lobby and level | ✅ 2026-12-13 |
| `mp-spectate.json` | #3 Stage A: bots are playing, game joins, spectates (avatar front-left, no notes), switches to the second player via *Next* | ✅ 2026-11-25 |
| `mp-introskip.json` | #5 soft-disable: game with IntroSkip installed, host forbids it → XC neutralizes IntroSkip, player is not blocked, IntroSkip is skipped in level | ✅ 2026-11-25 |
| `mp-suggest.json` | Bot suggests song + No Fail, host adopts both via the vanilla player list | ✅ 2026-11-25 |
| `mp-join-download.json` | Phase 3: bot hosts with a real BeatSaver map, game joins via code, downloads the map automatically, plays the round | ✅ 2026-11-25 |
| `mp-lobby-ui.json` | Lobby bar: code hidden, reveal, reroll code, public; bot joins, game leaves room and rejoins via the vanilla server browser | ❌ 2026-12-13: fails at the `BETTER SONG SEARCH` lobby tab step (the scenario finds no *Open Better Song Search* button and no `BSSFlowCoordinator`), since at least 2026-12-12; everything before that step passes. The tab itself works in the real game (confirmed by Erik on 2026-12-13), so this is a scenario / container problem that still needs looking into |
| `mp-sync.json` | Sync with others: bots host Gloom (d7fa, Hard) and actually hit their notes (swings timed to notes, note events); game plays along, drift is measured, lanes with note models, side-view screenshots, vanilla pause menu without Restart while song keeps playing | ✅ 2026-11-25 |
| `mp-quickplay-pool.json` | Quick Play without suggestion: server picks a song from its pool, game downloads it from BeatSaver, round starts | ✅ 2026-11-25 |
| `mp-quickplay.json` | Quick Play: vanilla selection (All), bot joins the same Quick Play room and suggests a song, all ready → server picks, waits for maps, countdown with gong, READY/SET/GO, synchronized start | ✅ 2026-11-25 |
| `mp-online-button.json` | Main menu "Online" button opens XC Multiplayer (XC settings on the left, fitting the screen; a Gameplay-tab setting is saved), Back returns to main menu | ✅ 2026-12-13 |
| `mp-room-options.json` | Room options: round-robin picking, per-player difficulty in lobby (no difficulty switch in pause menu), 2 s countdown, skip results, then Bot1's turn to pick | ✅ 2026-12-13 |
| `mp-map-share.json` | Map sharing: bot host plays a map not on BeatSaver; game requests it, bot uploads it, game downloads it from the server, validates and plays it | ✅ 2026-11-25 |
| `mp-spectate-replay.json` | Spectating Stage B: bots send real note events for map 43a1f, game spectates and replays the hits | ✅ 2026-11-25 |
| `mp-pause.json` | In-round pause: vanilla pause menu without Restart while song continues; *Continue* closes it, *Menu* exits the level | ✅ 2026-11-25 |
| `module-toggle.json` | XC menu, live toggle on/off of XC.Sample, solo level with module active, exit via pause menu, zero errors | ✅ 2026-12-13 |
| `voice-chat.json` | Voice settings tabs (each must fit its screen), contextual voice controls, local voice bot, Opus playback, mute sync and live reconnect | ✅ 2026-12-13 |
| `mp-layout.json` | Page layout: hub, Multiplayer settings on the main screen (no heading) and on the left screen (heading), standard and compact menus, lobby tabs; every XC page must fit its screen | ✅ 2026-12-13 |
| `mp-live-ranking.json` | Setting *Live ranking* = `Left`, round with a bot, the floating panel is created at that place (`Live ranking panel placed: Left.`). Needs the Counters+ `XC Live` counter off (`UserData/CountersPlus.json`), otherwise Counters+ shows the ranking and no panel is created | ✅ 2026-12-13 |
| `mp-player-management.json` | Open player details from the kick icon, cancel Ban, reopen via the row and confirm Kick against a bot | ✅ 2026-12-13 |

## Quest (On-Device Checks)
The Quest build carries a small file-based dev harness (`quest/xc-core/src/quest/dev_harness.cpp`), driven over Wireless ADB by `quest/test_harness.sh` (default headset `192.168.178.51:5555`, override with `XC_QUEST_SERIAL`):
```bash
./quest/keep_awake.sh on                       # wake the headset without wearing it
./quest/xc-core/deploy.sh 192.168.178.51:5555 --restart
./quest/test_harness.sh open_hub               # or open_voice, open_mp, open_mp_settings, create_room, state, ...
./quest/test_harness.sh settings_tab 2         # tab index on the visible XC settings page (Voice or Multiplayer)
./quest/test_harness.sh avatar_probe           # start one game avatar instantiation; `avatar_probe status` reports how long it took
./quest/test_harness.sh mute on                # silence the game (AudioListener volume 0) for unattended runs; resets with the next game start
./quest/test_harness.sh live_ranking Left      # set the "Live ranking" position (FarLeft | Left | Right | FarRight | Top) and move a visible panel
./quest/test_harness.sh qounters               # Qounters++ integration: attached or why not, and whether the counter replaced the panel in this level
./quest/test_harness.sh qounters template 0    # the counter group the "XC Live Ranking" template adds for that anchor (0 Left, 1 Right, 2 Top, 3 Bottom, 4 Center), as Qounters++ config JSON
./quest/test_harness.sh qounters preview       # the sample ranking shown in the Qounters++ editor
./quest/test_harness.sh spectate_probe         # while spectating: event system, input module, pointer and what a ray at each panel button hits
./quest/test_harness.sh spectate_probe click 1 # click the panel button with that index (0 Previous, 1 View, 2 Avatars, 3 Next) and report the change
./quest/test_harness.sh gc                     # GC.Collect + Resources.UnloadUnusedAssets, to provoke crashes from stale managed pointers
./quest/test_harness.sh snap center hub        # render a 1280x720 view (center | left | right | wide | hud | gameplay | pause)
./quest/test_harness.sh pull /tmp/xc_quest_shots
./quest/keep_awake.sh off                      # afterwards; also restore `settings put system screen_off_timeout 60000`
```
`state` reports `gameAvatars=<attached>/<remote players>`; with a bot in the room (`XC.FakeClient --scenario idle` against the same server) it must reach `1/1` within a few seconds of a cold start, and `XC.Multiplayer.log` shows `Loading game avatar …` followed by `Game avatar attached …`.

It has no `layout` / `expect_fits` equivalent: Quest layouts are judged from the snapshots. Settings pages verified on a Quest 3 (`1.40.8`) on 2026-12-13.
