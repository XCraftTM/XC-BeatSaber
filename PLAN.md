# XC for Beat Saber – Project Plan (v2)

> **Project:** Modular mod framework **XC Core** + first module **XC Multiplayer** with **dedicated server infrastructure**
> **Target versions:** PC **1.40.8** & **1.44.1** (BSIPA) · Meta Quest **1.40.8** & **1.45.3** (Scotland2, C++)
> **Status:** 2026-12-14 – v0.3.0: All 4 target platforms built and packaged (**PC 1.40.8**, **PC 1.44.1**, **Meta Quest 1.40.8**, **Meta Quest 1.45.3**) plus **XC.Server** (.NET 10, ENet UDP + REST, GHCR). Verified with 460 .NET unit tests, C++20 host tests, `check_ui_parity.py`, live PC `fpfc` harness runs on 1.40.8, and live 2-player PC ↔ Meta Quest 3 crossplay verification on 1.40.8 (Quest 1.45.3 VR playtest pending).
> **Companion file:** [`AGENTS.md`](./AGENTS.md) – binding rules for code, comments, and updates (humans *and* AI assistants)

---

## 0. Summary

**What changed compared to v1:** We do **not** build on Vanilla Multiplayer, MultiplayerCore, or BeatTogether. Instead:

1. **XC Core**: a custom in-game framework (dedicated menu button, module list with on/off toggles, settings, theme, logging, config, networking base). Each module is its own DLL.
2. **XC Multiplayer**: the first module. Custom lobby, custom network protocol, custom server.
3. **XC Server**: dedicated server (.NET 10, Docker) on your root server.

**Core idea of XC Multiplayer:** *Everyone plays the level locally as a regular solo level, and the server synchronizes them.* The server determines a shared start time, and everyone starts at that exact moment. During gameplay, scores, poses (head/hands), and note events flow through the server. This eliminates the hard-to-mod Vanilla MP completely. Moreover, several of your requested features become **simpler than in v1**: jumping in mid-song is simply "start level at second X", and spectating is a "live replay".

**The data partially confirms your maintenance assessment:** The BeatTogether client was last updated in October 2024 (for 1.37.5). Since December 2025, MultiplayerCore only has a branch "Initial working update for 1.42.0". The BeatTogether server remained active through April 2026. The client side in particular is therefore heavily tied to Vanilla internals and lags behind.

---

## 1. Decisions

### Decided (by you)
- ✅ Custom infrastructure (client networking + server), no Vanilla MP / MultiplayerCore / BeatTogether
- ✅ Modular design with XC branding; modules can be toggled on and off in-game
- ✅ Clean, well-commented, update-friendly code + documentation for humans and AI assistants
- ✅ **E8 – Target versions & platforms:** PC **1.40.8** + **1.44.1** as well as Meta Quest **1.40.8** + **1.45.3** with crossplay through the same `XC.Server` (see [`docs/quest-architecture.md`](./docs/quest-architecture.md))
- ✅ **E9 – Unified crossplay transport (Option A):** Migration from LiteNetLib (C#-only) to a shared C/C++ UDP transport (**ENet**) for server, PC, and Quest
- ✅ **E10 – Voice chat (`XC.Voice`):** Standalone XC module, not limited to multiplayer: persistent voice channel via code in settings (auto-connects on game launch) **and** an option for classic multiplayer-only mode (see [`docs/features/voice-chat.md`](./docs/features/voice-chat.md))

### Open (each with a recommendation; without feedback, the recommendation applies)

| # | Question | Recommendation |
|---|---|---|
| E1 | **Names/IDs** | Framework `XC Core` (plugin ID `XC.Core`), modules `XC.<Name>` (e.g., `XC.Multiplayer`), repo `XC-BeatSaber` |
| E2 | **One module = own DLL?** | ✅ Yes. `XC.Core.dll` + `XC.Multiplayer.dll`. Friends can omit modules, modules can be updated individually, and failures stay isolated |
| E3 | **Pause in multiplayer** | Pausing allowed. Afterwards you jump back to the synchronized song position (same technique as #6 jump-in) |
| E4 | **Leaderboards (BeatLeader/ScoreSaber)** | Because levels run as regular solo levels, those mods would upload scores. Recommendation: regular MP play → upload **only if allowed by host**; jump-in/pause resume (practice) → **always disabled** |
| E5 | **Server address** | Subdomain on your root server (e.g., `xc.<your-domain>`): HTTPS for the API via your reverse proxy, UDP port exposed directly |
| E6 | **Language** | Code, comments, commits, and all repository documentation (`README.md`, `docs/`, `PLAN.md`, `CHANGELOG.md`) are written in English |
| E7 | **Authentication** | MVP: platform user ID + name, access via room code (sufficient for friends). Later: server-side Steam ticket verification |

---

## 2. Research Findings (Relevant for v2)

### 2.1 What We Adopt / Learn
| Source | Takeaway |
|---|---|
| **ChatPlexSDK_BS** (MIT) | Good blueprint for a module system: mods register "modules", and the SDK displays settings and on/off toggles. Also provides version-specific helpers for launching levels (`CP_SDK_BS.Game.LevelSelection/Levels`) and level events via patches on `…ScenesTransitionSetupDataSO.Init`. **Inspiration only**, not a dependency |
| **BeatTogether Server** (MIT) | Proven timing values as a starting point: song start = server time + 500 ms + buffer, 15 s load timeout each, 20 s results wait time (too long for us → #2) |
| **Vanilla protocol** | Changed between 1.40.8 and 1.42.0. That exact risk disappears with our own protocol |
| **IntroSkip** | Loads only in solo/campaign levels. Since we run solo levels, it would be **active** → lobby rules (#5) become mandatory |
| **BeatLeader Replays** (BSOR format, open) | Inspiration for "spectating = live replay" (poses + note events) |

### 2.2 Technical Facts About the Game
- Mods: `net472`, Unity. The networking library **LiteNetLib is already shipped with the game** (`Beat Saber_Data\Managed\LiteNetLib.dll`). Shipping our own copy under the same name causes conflicts; using the game's copy ties us to its version. **Solution:** build LiteNetLib (MIT) from source under our own assembly name (`XC.LiteNetLib`) → independent of game updates.
- Modding stack 1.40.8 (BeatMods): BSIPA 4.3.6, SiraUtil 3.2.1, BSML 1.12.5, SongCore 3.15.3, BeatSaverSharp 3.4.5.
- Multiplayer+ (BS+) is closed source and uses its own servers → no reusable code.

### 2.3 Why Our Own Approach Is More Maintainable
Vanilla MP is entangled with many game classes (lobby controllers, player facades, spectator spots, packet serializers). XC Multiplayer needs only a small set of relatively stable touchpoints:

| Touchpoint | Purpose |
|---|---|
| Menu button (BSML API) | Open XC menu |
| Launch level (solo, with practice start time) | Synchronized start, jump-in, pause resume |
| Level data (`BeatmapLevel`/`BeatmapKey`, SongCore) | Map selection, hash, download |
| Song time (`AudioTimeSyncController`) | Synchronization |
| Score/note events (ScoreController, BeatmapObjectManager) | Live scores, spectating |
| Controller/head poses | Avatars, spectating |
| Player data/settings | Name, height, left-handed mode, colors |

These touchpoints are consolidated inside **per-version game adapters** (see 3.6). Porting to 1.44.1 only touches that layer.

---

## 3. Architecture

### 3.1 Big Picture

```
┌──────────────────────── Beat Saber (PC) ────────────────────────┐
│  XC.Multiplayer.dll   (module)     XC.<Future>.dll  (module)    │
│        │ uses public XC Core API only                           │
│  XC.Core.dll  ─ Module system · Menu/UI/Theme · Config · Logging│
│               ─ Network client (ENet / xc_enet.dll) · Time sync │
│               ─ Game adapters (1.40.8 / 1.44.1)                 │
│  BSIPA · SiraUtil · BSML · SongCore                             │
└───────────────┬──────────────────────────────┬──────────────────┘
                │ HTTPS (REST)                 │ UDP (ENet)
                │ Rooms, status, version       │ Real-time: lobby, sync, poses, scores, voice
┌───────────────▼──────────────────────────────▼──────────────────┐
│ XC.Server (.NET 10, Docker, root server)                        │
│  API · Room management · Session/Relay · Clock · Rules · Voice  │
└─────────────────────────────────────────────────────────────────┘
        XC.Protocol (netstandard2.0 + C++20 Quest) ← shared by clients AND server
```

### 3.2 XC Core (Framework)
- **Module system:** Each module is a standalone BSIPA plugin that registers with XC Core (`IXcModule`: Id, Name, Description, Version, Icon, settings view, `Enable()`/`Disable()`).
- **In-game on/off:** XC menu → module list with toggles. Modules bind their installers/patches via XC Core. **Changes take effect on the next scene transition or menu rebuild.** This is deliberate because it is more robust than hot-unloading mid-game. Disabled modules apply no patches.
- **Isolation:** If a module throws an error on startup, only that module is disabled and marked as "Error" in the XC menu.
- **Shared services:** Config (JSON per module under `UserData/XC/`), logging (prefix per module), UI components in the **XC theme (Aqua)**, network client, time sync, game adapters, version/update check (possibly via XC Conduit later).

### 3.3 XC Multiplayer – Flow

```
Menu ─► XC ─► Multiplayer ─► Create room / enter code
   Lobby: Player list · Map selection (host) · Modifiers · Rules · Ready
   Host: Start/Force Start ─► Server: all maps present? ─► Start time T (server time)
   All clients: load level as solo level, start synchronously at T
   During gameplay: scores (≈2–5 Hz), poses (≈30 Hz), note events ─► Server ─► others
   End: results ─► Server ─► Results screen ─► (configurably brief) ─► Lobby
```

Core building blocks:
- **Time sync:** NTP-like (ping/pong, median over multiple samples) → every client knows `ServerTime = localTime + offset`. This is the foundation for everything synchronized.
- **Song distribution:** Map hash → missing locally → download via BeatSaver API → SongCore reloads. OST/DLC: verify ownership, otherwise block start for that player.
- **Synchronize player settings:** Modifiers from the lobby are enforced on start. Personal settings (NJS offset, left-handed mode, height) are sent along because spectators need them.
- **Results:** Custom XC results screen (ranking, accuracy, misses).
- **Avatars:** MVP = simple heads/sabers rendered from pose data. Optional Custom Avatars integration later.

### 3.4 XC Server
- **.NET 10**, single process, Docker image (`ghcr.io/xcrafttm/xc-server`); ASP.NET Core Minimal API (HTTPS behind reverse proxy) + ENet UDP port.
- **Server-authoritative** for: room state, host permissions, ready/start, start time, rules, results wait time. Clients send requests; the server decides.
- **Relay** for real-time data (poses, scores, note events). In-memory state, no database in MVP.
- Endpoints (MVP): `GET /status` (version, protocol), `POST /rooms`, `GET /rooms/{code}`; everything else runs over UDP.

### 3.5 Protocol (XC.Protocol)
- **One shared library** for client and server (`netstandard2.0`) → no drift possible between client and server.
- Handshake: protocol version + mod version + module capabilities. Incompatible versions produce a clear in-game message instead of a silent failure.
- Versioned packets (`byte Version`); only append new fields. Channels: *reliable ordered* (lobby, start, results), *unreliable sequenced* (poses), *reliable* (note events).
- Every packet is documented in `docs/protocol.md` and covered by tests (roundtrip, size).

### 3.6 Version Adapters (for Future Updates)
- Per project: `Game/Abstractions/` (interfaces, version-independent) + `Game/V1_40_8/` (implementation, patches).
- Modules and features see **only interfaces**, e.g. `ILevelLauncher.StartLevel(LevelRef, StartOptions)`, `ISongClock`, `IPoseSource`, `INoteEventSource`.
- Every patch carries a header with `Verified: 1.40.8`. `docs/game-hooks.md` lists all touchpoints → port checklist.

---

## 4. Your Proposals – Re-evaluated for Custom Infrastructure

| # | Feature | Feasible? | Effort (v1 → v2) | Approach in v2 |
|---|---|---|---|---|
| 1 | Force Start | ✅ | ●○○○○ → ●○○○○ | Host button → server starts without everyone ready; players missing the map → spectator/lobby |
| 2 | Quick return to lobby | ✅ | ●●○○○ → ●○○○○ | Server rule "all finished → show results immediately", configurable wait time per room, custom results screen with "To Lobby" button |
| 3 | Spectating (back-right, synced song, switch players) | ✅ | ●●●●○ → ●●●●○ | **Live replay:** spectator loads the same map locally (without own sabers/score) using the target player's settings; their sabers/head are drawn from poses, and their hits/misses are applied from note events. Spectator camera is offset back-right |
| 4 | Level music in lobby, synced | ✅ | ●●●○○ → ●●○○○ | Lobby is our own UI: load song locally, `Position = ServerTime − StartTime`, play; volume/mute control |
| 5 | Block mods like IntroSkip for others | ⚠️ partially | ●●○○○ → ●●○○○ | Room rules + mod list in handshake → **server** rejects "Ready" when forbidden mods are active; soft-disable adapters for known mods. **Not a true anti-cheat** (modified clients can lie) |
| 6 | Jump in mid-song (Practice) | ✅ | ●●●●● → ●●○○○ | Start level with practice start time = current synchronized song time; others see you immediately (poses/scores run normally). Score upload disabled |

### Important Details
- **Spectating & latency:** Poses arrive with network latency. The spectator therefore intentionally runs ~100–150 ms behind real time (buffer + interpolation) so sabers and notes line up.
- **Spectating & determinism:** Note positions depend on personal settings (NJS/reaction-time mods, left-handed mode, player height for walls). These values are sent at start and applied by the spectator. Test Noodle/Chroma maps first.
- **#5 and fairness:** Because everyone plays solo levels, all gameplay mods are active there. The rule list should suggest common candidates (IntroSkip, NJS Fixer, etc.) and let the host customize it.

---

## 5. Repository Structure

```
XC-BeatSaber/
├─ AGENTS.md · CLAUDE.md · PLAN.md · README.md · CHANGELOG.md
├─ Directory.Build.props · .editorconfig · XC.sln
├─ docs/
│  ├─ architecture.md          ← layers, data flows, sequence diagrams
│  ├─ module-system.md         ← how to build a new XC module
│  ├─ protocol.md              ← all packets + REST endpoints
│  ├─ game-hooks.md            ← all game touchpoints (verified versions)
│  ├─ version-matrix.md        ← game version ↔ dependencies ↔ adapters
│  ├─ server-operations.md     ← Docker, ports, configuration, updates
│  ├─ updating-game-version.md ← port checklist
│  └─ features/*.md            ← per-feature specifications
├─ src/
│  ├─ XC.Protocol/             ← netstandard2.0, packets & models (client + server)
│  ├─ XC.Core/                 ← net472, framework plugin
│  │  ├─ Modules/ · UI/ · Config/ · Logging/ · Networking/ · Time/
│  │  └─ Game/ { Abstractions/, V1_40_8/ }
│  ├─ XC.Multiplayer/          ← net472, module plugin
│  │  ├─ Lobby/ · Session/ · Gameplay/ · Results/ · Avatars/
│  │  ├─ Features/ { ForceStart, QuickReturn, RoomRules, LobbyMusic, JumpIn, Spectate }
│  │  └─ Game/ { Abstractions/, V1_40_8/ }
│  └─ XC.Server/               ← .NET 10, Dockerfile
├─ third_party/LiteNetLib/      ← MIT, built as XC.LiteNetLib
├─ tests/
│  ├─ XC.Protocol.Tests/       ← roundtrip, sizes, version compatibility
│  └─ XC.Server.Tests/         ← room/start logic, time sync
└─ tools/
   └─ XC.FakeClient/           ← console bot: joins rooms, readies up, sends scores/poses
```

**`XC.FakeClient` matters:** It lets you test multiplayer solo on a single PC (bot players), and lets Claude Code test server flows automatically without the game.

---

## 6. Roadmap

### 6.1 Current Status (2026-12-13)
| Area | Status |
|---|---|
| `XC.Protocol` | ✅ 58 packets (incl. Voice 90–96 & Ban), 28 models, serialization, time-sync estimator, 270 tests + 124 golden binary vectors |
| `XC.Server` | ✅ REST + ENet UDP, lobby (host, kick/ban, transfer, map, ready, song modes), Quick Play + song pool, round (loading, synced start, live scores, note events, results), Force Start, instant return, map sharing, 20 s heartbeat health check, voice chat SFU (`VoiceChannelRegistry`), rate limits, 165 tests, Docker image (GHCR) |
| `XC.FakeClient` | ✅ `idle` + `smoke` + `--note-map` + `--voice-code`/`--voice-tone` (Opus test bot) |
| `XC.Core` (PC 1.40.8 & 1.44.1) | 🟢 Running in-game (1.40.8 & 1.44.1, fpfc): module system (auto-discovery, live on/off, fault isolation), `IXcRoomContext`, shared `IXcPlatformUserProvider` (`IPlatformUserModel` / `OculusStudios.Platform.Core.IPlatform`), XC menu with module list, status line, per-module settings views, JSON config, ENet network client |
| `XC.Sample` | 🟡 Builds, sample module |
| `XC.Multiplayer` (PC 1.40.8 & 1.44.1) | 🟢 Running in-game (1.40.8 & 1.44.1 fpfc + live crossplay) with **UI built from the original multiplayer screens**: MP+-style lobby, server browser, Quick Play, join by code, song browser/BetterSongSearch, BeatSaver cover preview + deferred download on start (incl. mid-round Watch/Jump-In), map sharing, synced start with 3D `READY · SET · GO`, original pause menu (song keeps running), live leaderboard (also as a Counters+ counter), native results, jump-in, real game avatars + real sabers with straight lanes/notes, spectating with configurable VR rig (`Right`/`Left`/`Back`/`POV`) & live replay, host Kick/Ban modal, song modes, per-player difficulty/modifiers. Automated harness scenarios green on 1.40.8 & 1.44.1; packaged via `tools/scripts/package_release.py` |
| `XC.Voice` (PC 1.40.8 & 1.44.1) | 🟢 **Running in-game (1.40.8 & 1.44.1, fpfc, `voice-chat` 33/33 green)** – `LobbyCode` (auto-connect), `MultiplayerOnly`, `AutoSwitch`, `Concentus 2.2.3` Opus, Unity 6-safe microphone capture + VAD, jitter buffer + PLC, BSML settings, visor HUD indicator |
| Meta Quest `1.40.8` | 🟢 **Full PC parity verified on Quest 3** (`XC-0.3.0-Quest-1.40.8.qmod`, Scotland2 C++20, NDK r27d): BSML-free glassy `XC.UI` 3-screen Lobby (with native Solo Left Screen, SongCore selector, and `MultiplayerResultsViewController`), 1:1 PC SDF & native Beat Saber icons, live REST/ENet Server Health Strip, MP ↔ Voice server sync, anti-spam Error Modals, occluded 3D Pill nametags, real `SaberModelController` sabers + trails, real non-simplified cloned lane notes/walls, vanilla multiplayer avatars, native lobby gong + 4-clip countdown audio, BeatSaver cover preview + auto-download, MapShare download & streaming HTTP PUT upload, synchronized Lobby Music, Room Rules (`ClientMods` + `Blocked mods`), Kick/Ban modal, Main Menu `Online` redirect, Jump-In, Live-Replay Spectating (`Right`/`Left`/`Back`/`POV`), 3D `READY · SET · GO`, Live Scoreboard (optionally as a Qounters++ counter, [`docs/features/qounters-live-ranking.md`](./docs/features/qounters-live-ranking.md)), and Opus+AAudio Voice Chat with Visor HUD |
| Meta Quest `1.45.3` | 🟢 **Built, ELF-verified & packaged** (`XC-0.3.0-Quest-1.45.3.qmod`, Scotland2 Unity 6.3 / NDK r29 / C++23, pure-JNI `HttpURLConnection` without `WebUtils`, 556/556 ELF symbols resolved; on-device VR playtest pending) |
| Root server deployment | ✅ Deployed at `https://xcbsmp.xcrafttm.dev` (UDP `7650`, GHCR `ghcr.io/xcrafttm/xc-server:0.3.0` + Portainer `deploy/stack.yml`) |

**Workflow:** Development and testing on the homelab. Beat Saber 1.40.8 is installed there (DepotDownloader, QR login), and `game-hooks.md` is verified. Erik runs game tests on Windows (VR or fpfc). The server moves to the root server last.


To be upfront: this is a large project. The **first real milestone is the MVP (Phases 0–4)**: playing a custom map together in sync, with live scores and results. Everything else builds on top of that.

### Phase 0 – Setup & Reconnaissance
- [ ] Confirm decisions E1–E7
- [x] Beat Saber 1.40.8 + BSIPA, SiraUtil, BSML, SongCore (homelab, for building)
- [ ] Gaming PC: Visual Studio 2022/Rider + BeatSaberModdingTools, .NET SDK (for net472 builds and .NET 10), Git; Claude Code in the repo
- [x] Inspect game DLLs with ILSpy (locally only) → populated `docs/game-hooks.md` with real signatures
- [x] Verify: build LiteNetLib from source as `XC.LiteNetLib` for net472 (also builds on Linux)
- **Done when:** Empty test plugin loads in-game; `game-hooks.md` is populated.

### Phase 1 – XC Core
- [x] Plugin skeleton, logging, config, module registry (`IXcModule`) – builds, not tested in-game
- [x] XC menu button, FlowCoordinator, module list with toggles, Aqua theme colors
- [x] Per-module settings pages (`AddSettingsView`) + status line (`IXcModuleStatus`)
- [x] Per-module fault isolation (not tested in-game)
- [x] Sample module `XC.Sample` (template + system test)
- **Done when:** Sample module can be toggled on/off in-game; `module-system.md` documentation is in place.

### Phase 2 – Protocol, Server Skeleton, Connection
- [x] `XC.Protocol` with handshake, ping/pong, error messages + tests
- [x] `XC.Server`: REST `/status`, `/rooms`, UDP sessions, Docker image
- [x] Deployment to root server (`https://xcbsmp.xcrafttm.dev`, UDP `7650`)
- [x] Client: connection, time sync (`XcConnection`, game-independent)
- [x] Connection status in XC menu (module status line)
- [x] `XC.FakeClient` (connect, join room, play round)
- **Done when:** Game + FakeClient are in the same room with stable time offset (jitter < ~10 ms).

### Phase 3 – Lobby
- [x] Server: create/join room by code, player list, host permissions (kick, transfer host)
- [x] Client UI for the above (XC menu → Multiplayer)
- [x] Server: map selection (host) + difficulty/modifiers, ready status
- [x] Client: map selection UI, download missing maps (BeatSaver) – automatically tested
- **Done when:** Two players see the same lobby, and missing maps download automatically.

### Phase 4 – Synchronized Gameplay (MVP) + #1 Force Start + #2 Quick Return
- [x] Server: start flow: load → report "ready" → start time from server
- [x] Client: load level, start in sync (song is held until server time, measured ~10 ms frame cadence, compensated)
- [x] Live scores to server/lobby, results in lobby
- [x] Live score HUD inside the level
- [x] Custom results screen, room settings (results wait time, score upload)
- [x] Server: Force Start, configurable results wait time, "all finished → proceed immediately"
- [x] Pause behavior per E3; score upload per E4
- **Done when:** 2+ players start with < ~50 ms offset, see live scores, and return to the lobby in < 5 s. → **MVP reached**

### Phase 5 – Avatars (Poses)
- [x] Pose stream (head + hands, 84 bytes, 30 Hz), interpolation – automatically tested (`mp-avatars`)
- [x] Simple avatars in lobby and gameplay (positioned alongside you). Open: full avatar models (Custom Avatars)

### Phase 6 – #5 Room Rules
- [x] Mod list (`ClientMods`), rule editor (host), server blocks "Ready", indicator in player list – automatically tested (`mp-rules`)
- [x] First soft-disable adapter (IntroSkip 4.0.6) – automatically tested (`mp-introskip`)

### Phase 7 – #6 Jump-In + #4 Lobby Music
- [x] "Jump in" during an active level (practice from synced time), score upload disabled – automatically tested (`mp-jump-in`)
- [x] Synced lobby music, volume/mute (`LobbyMusicVolume`) – automatically tested

### Phase 8 – #3 Spectating (Live Replay)
- [x] Spectator mode Stage A (own sabers/score disabled, no notes, target player's avatar) – automatically tested (`mp-spectate`)
- [x] Stage B: note event stream (live replay with notes) – automatically tested (`mp-spectate-replay`); with buffer delay (0.75 s) and level on the lanes (real note models, walls)
- [x] Back-right positioning, switching between players (*Previous*/*Next*)
- [x] Tests with Noodle/Chroma maps: 43a1f (Chroma + Noodle, v3) in a round (`mp-map-share`) and while spectating with live replay (`mp-spectate-replay`) with zero errors; maps requiring Vivify are rejected during map sharing (loads asset bundles)

### Phase 9 – Polish & Release (Private for Friends)
- [x] README/installation (release zip with instructions, `tools/scripts/package_release.py`), CHANGELOG, version matrix
- [x] Compatibility tests with common mods (see `version-matrix.md`); server operations docs + `deploy/docker-compose.yml`
- [ ] VR test by Erik, migration to the root server
- [ ] Optional: distribution via XC Conduit

### Ideas from BeatUpRcelyte (Unlicense, report from 2026-11-25)
- [x] Per-player download progress in the player list (status + percentage, unreliable with sequence number, final state reliable)
- [x] Map sharing between players (via the server over HTTP instead of peer-to-peer) for maps not on BeatSaver (chunks + SHA-256, size limit, only allowlisted mod requirements)
- [x] Per-player difficulty/modifiers (room option) (chosen in the lobby; no switching mid-level, decision 2026-11-25)
- [x] Additional song modes: Host, Vote, Round-Robin, Random Player + server song pool for Quick Play
- [x] Drop poses/scores to congested connections when their reliable queue backs up
- [x] Reconnecting with the same user ID immediately replaces the old session
- [x] Host options: countdown length, skip results · [x] Option to hide other players' notes (*Others' notes*)

### Phase 10 – Stabilization, Security & Architecture Hygiene (Audit 2026-12-10)
- [x] Package 1: Server correctness & security (`RoundCoordinator` quit/failed timeout & late-joiners, `Room.RequestStart` vote order, `PUT /maps/{hash}` auth/limit/Kestrel 50 MB, `LevelRef.CustomLevelHash` validation & zip-bomb protection, `_reconnectHosts` leak & host-reclaim hardening, `UdpTransport` loop)
- [x] Package 2: Client stability & lifecycle leaks (`SpectatorControlsViewController`, `MultiplayerSession` disconnect/`RunServerTask`, `RoundGameplayController` gate freeze, `XC.Core` live toggle/isolation/`XcConnection.PingMs`, Vanilla UI cleanup, `Game/V1_40_8` adapter fixes)
- [x] Package 3: VR performance & polish (zero-alloc float serialization, fewer per-frame allocations, `Material` cleanup, `PerPlayerDifficulty` on lanes, TMP rich-text escaping)
- [x] Package 4: Layout & architecture (Rule 2 encapsulation for multi-version support, clean up `XC.LiteNetLib` reference, `.gitignore`/`.dockerignore`/Docker hardening, script hardening)
- [x] Package 5: Documentation consolidation (`docs/protocol.md`, `docs/game-hooks.md`, `AGENTS.md`, `docs/architecture.md`, `docs/version-matrix.md`, `CHANGELOG.md`)

### Phase 11 – Unified Crossplay Transport (Option A: ENet)
- [x] `ENet-CSharp 2.4.8` (server/tools) + `third_party/enet/ENet.cs` (`xc_enet.dll` in `Libs/Native/` to avoid collision with Beat Saber's own `enet.dll`) + `third_party/enet/enet.h` (MIT, for Quest C++); `LiteNetLib` removed
- [x] `XC.Server.Transport` and `XC.Core.Networking` migrated to ENet (incl. 4th channel `Voice` and `EnetRuntime` for BSIPA `Libs/Native/xc_enet.dll`)
- [x] All unit & E2E tests (`XC.NoGame.slnf`, 369 tests), `XC.sln`, and full in-game scenario `mp-round` (57/57 steps) green on ENet

### Phase 12 – XC Voice Chat (`XC.Voice`, [`docs/features/voice-chat.md`](./docs/features/voice-chat.md))
- [x] `IXcRoomContext` in `XC.Core.Api` + integration in `XC.Multiplayer`
- [x] Voice packets (IDs 90–96, `RoomState` v5 `VoiceToken`) in `XC.Protocol` + voice SFU relay in `XC.Server` + unit/E2E tests & `XC.FakeClient` Opus test bot (`--voice-code`, `--voice-tone`)
- [x] PC module `src/XC.Voice/` (`Concentus 2.2.3` Opus, microphone selection + resampling + VAD, jitter buffer + PLC, mute toggle, BSML settings, HUD indicator, `LobbyCode` auto-connect, `MultiplayerOnly` & `AutoSwitch`)
- [x] In-game harness scenario `voice-chat.json` (31/31 steps green: live ENet connect, live Opus decoding, HUD speaker indicator, mute sync, live toggle off/on) *(real-world VR microphone test by Erik still pending)*

### Phase 13 – PC Port Beat Saber 1.44.1 (Unity 6)
- [x] Multi-version build (`-p:GameVersion=1.40.8|1.44.1`, `BS_1_44_1`, auto-rewritten `manifest.json`) + `IXcPlatformUserProvider` (`OculusStudios.Platform.Core.IPlatform`) + Unity 6 `AudioClip.GetData` delegate fix
- [x] Verified `docs/game-hooks.md`, `docs/version-matrix.md`, live `fpfc` harness scenarios on `1.44.1_20239`, and packaged `XC-0.1.0-BeatSaber-1.44.1.zip`

### Phase 14 – Meta Quest (`1.40.8` → `1.45.3`, [`docs/quest-architecture.md`](./docs/quest-architecture.md))
- [x] Golden protocol test vectors (`protocol/vectors/vectors.bin`, 124 vectors) + `quest/xc-protocol` (C++20, no-throw, 4,845 assertions + 20,000 fuzz frames under ASan+UBSan & `-fno-exceptions`)
- [x] `quest/xc-core` (Scotland2 unified `libxc-core.so` with `RoomContext`, ENet, BSML XC Hub, verified on Meta Quest 3 `1.40.8_7379`)
- [x] `quest/xc-voice` (Opus 1.5.2 NEON + Android AAudio API 29, lock-free SPSC ring buffers, RMS VAD + PTT/Toggle + Visor HUD, live ASan+UBSan E2E verified against `https://xcbsmp.xcrafttm.dev`)
- [x] `quest/xc-multiplayer` for Quest `1.40.8` (full PC parity verified live on Meta Quest 3 with real `SaberModelController` sabers + trails, cloned lane notes/walls, vanilla multiplayer avatars, native Browser/Lobby/Results UI, native lobby gong + countdown audio, BeatSaver cover preview + deferred downloads, MapShare upload/download, SongCore, Lobby Music, Room Rules, Kick/Ban modal, Jump-In, Live-Replay Spectating, and `.qmod` packaging via `tools/scripts/package_qmod.py`)
- [x] Quest `1.45.3` (Unity 6.3 / NDK r29 / C++23) multi-version profile (`versions/1.45.3/`, `bs_compat.hpp`, pure-JNI `HttpURLConnection`, 556/556 ELF symbols verified, packaged `XC-0.1.0-Quest-1.45.3.qmod`) — *(on-device Quest 3 VR playtest pending)*

### Later
- Steam ticket auth, democracy/voting extensions, saving replays (almost free to derive from spectating), optional 3D spatial audio in multiplayer.

---

## 7. Working with Claude Code
1. Claude Code runs **on the gaming PC** in the repo because client builds need the game DLLs (`BeatSaberDir` in `.csproj.user`, not tracked in Git). Server and protocol can also be built and tested without the game.
2. Per phase/feature: **specification first** (`docs/features/<x>.md`), you approve, then code.
3. Server logic is verified automatically with tests and FakeClient. You run game tests (VR or `fpfc`), and logs from `Logs\_latest.log` go back to Claude Code.
4. Small commits, documentation always in the same commit.

---

## 8. Risks

| Risk | Mitigation |
|---|---|
| Large scope (lobby, UI, avatars, results all built from scratch) | Clear MVP boundary (Phase 4); avatars/spectating come afterwards |
| Inaccurate synchronized start (load times, audio latency) | Server start time with buffer + time sync; logged measurements; fine adjustment via song time |
| Mods in solo levels affect fairness | Room rules (#5), modifier enforcement; communicate clearly as "friend-group fairness" |
| Leaderboard uploads from MP rounds | E4: upload controllable, always off in practice |
| Spectating: discrepancies with Noodle/Chroma or player settings | Send settings along; fallback to "show sabers/score only" |
| LiteNetLib conflict with game DLL | Custom assembly name `XC.LiteNetLib` |
| Server security (exposed UDP port) | Room codes, rate limits, size limits, never trust client data for server decisions |
| Game updates | Adapter layer + `game-hooks.md` + port checklist |

---

## 9. Sources
- BeatSaberPlus / ChatPlexSDK_BS: https://github.com/hardcpp/BeatSaberPlus · https://github.com/hardcpp/ChatPlexSDK_BS/tree/master1.40.0-1.40.8
- MultiplayerCore (branch status): https://github.com/Goobwabber/MultiplayerCore
- BeatTogether Client/Server: https://github.com/BeatTogether/BeatTogether · https://github.com/BeatTogether/BeatTogether.DedicatedServer
- IntroSkip: https://github.com/Loloppe/Intro-Skip
- LiteNetLib: https://github.com/RevenantX/LiteNetLib
- BeatMods (1.40.8 versions): https://beatmods.com
- BSMG Wiki – PC Mod Development: https://bsmg.wiki/modding/pc/setup.html
