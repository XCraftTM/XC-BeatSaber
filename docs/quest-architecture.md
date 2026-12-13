# Multi-Version & Quest Architecture (Crossplay)

> **Status:** Active crossplay builds across **PC `1.40.8` & `1.44.1`** and **Meta Quest `1.40.8` & `1.45.3`** (Option A: unified ENet UDP transport)  
> **Goal:** Unified server (`XC.Server`) with full crossplay between **PC** (`1.40.8`, `1.44.1`) and **Meta Quest** (`1.40.8`, `1.45.3`) for all XC modules (`XC.Core`, `XC.Multiplayer`, `XC.Voice`).

---

## 1. Target Platform Matrix

| Platform | Runtime / Language | Mod Stack | Target Versions |
|---|---|---|---|
| **PC (Windows/Proton)** | Mono / C# (`net472`) | BSIPA, SiraUtil, BSML, SongCore | **1.40.8** (active), **1.44.1** (active, Unity 6) |
| **Meta Quest (Android ARM64)** | IL2CPP / **C++20 (`1.40.8`) & C++23 (`1.45.3`)** | Scotland2, `beatsaber-hook`, `custom-types`, `lapiz`, Quest-`bsml`, Quest-`songcore` (`flamingo` + JNI `HttpURLConnection` on `1.45.3`) | **1.40.8** (active, NDK r27d), **1.45.3** (active, NDK r29 / Unity 6.3) |
| **Server** | .NET 10 (Linux Docker) | ASP.NET Core Minimal API + ENet | platform-independent (serves all clients) |

---

## 2. Transport Migration (Option A: Unified C/C++ UDP Transport)

### Why move away from LiteNetLib?
`LiteNetLib` is a pure C# library without a wire-compatible C++ implementation. Since Quest mods run natively in C++, PC, Quest, and the server need a shared UDP wire protocol.

### Chosen Transport: **ENet**
- Lightweight, proven C library (MIT license), supporting reliable ordered, reliable unordered, and unreliable sequenced packets across multiple channels – matching `DeliveryChannel` exactly:
  - Channel `0`: `ReliableOrdered` (lobby, start, results, note events, voice control)
  - Channel `1`: `ReliableUnordered`
  - Channel `2`: `Sequenced` (poses, live scores, download progress)
  - Channel `3`: `Voice` (Opus audio frames, unreliable/sequenced)
- **Per-platform integration:**
  - **Quest (C++):** ENet compiled directly as a C/C++ submodule / QPM or CMake target (`third_party/enet/`).
  - **Server (.NET 10 / Linux):** Native `libenet.so` (built from `third_party/enet/` in the Docker image) + thin P/Invoke wrapper behind `UdpTransport`.
  - **PC client (`net472` / Windows):** Native `enet.dll` (Windows x64, shipped in `Libs/`) + the same thin P/Invoke wrapper in `XC.Core/Networking/`.
- **Rule from `AGENTS.md §3` remains intact:** Only `XC.Core.Networking` (or `quest/xc-core`) and `XC.Server.Transport` know about ENet; protocol and game logic remain completely transport-independent.

---

## 3. Protocol Parity Between C# and C++

Our binary protocol (`XC.Protocol`, little-endian, explicit versioning) is a great fit for C++. To rule out silent serialization mismatches across 48+ packets:
1. **`XC.Protocol` (C#) remains the reference specification.**
2. **`XC.Protocol.Tests` generates golden binary test vectors** (min/max samples of all packets + older packet versions) under `protocol/vectors/`.
3. **`quest/xc-protocol`** contains a native C++20 test suite (runs directly on Linux via `ctest`, no Quest device required!) that round-trip verifies every packet against the same test vectors.

---

## 4. Repository Layout

The existing `.NET` paths under `src/` remain intact (no unnecessary breakage in `XC.sln`, `Dockerfile`, or `Client.Build.targets`); the Quest code lives cleanly separated under `quest/`:

```text
XC-BeatSaber/
├─ src/                          ← .NET (protocol, server, PC client)
│  ├─ XC.Protocol/               ← netstandard2.0 (reference protocol)
│  ├─ XC.Server/                 ← .NET 10 (REST + ENet UDP + voice relay)
│  ├─ XC.Core/                   ← PC framework (net472)
│  ├─ XC.Multiplayer/            ← PC multiplayer (Game/V1_40_8/, later Game/V1_44_1/)
│  ├─ XC.Voice/                  ← PC voice chat (net472, planned)
│  └─ XC.Sample/                 ← sample module
├─ quest/                        ← C++20 / QPM / CMake (Android ARM64, planned)
│  ├─ xc-protocol/               ← C++ serialization + Linux CTest against protocol/vectors/
│  ├─ xc-core/                   ← Quest framework (module system, menu, config, ENet)
│  ├─ xc-multiplayer/            ← Quest multiplayer (game/v1_40_8/, game/v1_45_3/)
│  ├─ xc-qounters/               ← optional Qounters++ bridge (libxc-qounters.so, 1.40.8, embedded in libxc-core.so)
│  └─ xc-voice/                  ← Quest voice chat (Oboe/AudioRecord + libopus)
├─ protocol/
│  └─ vectors/                   ← golden binary test vectors (C# ↔ C++ parity)
├─ third_party/
│  ├─ LiteNetLib/                ← (until transport migration completes)
│  └─ enet/                      ← (after migration to Option A)
├─ tests/                        ← .NET xUnit tests
├─ tools/                        ← XC.FakeClient, XC.TestHarness, harness/, scripts/
└─ deploy/                       ← docker-compose.yml
```

---

## 5. Multi-Version Strategy (PC & Quest)

### PC (`1.40.8` + `1.44.1`)
- Before porting to `1.44.1`, the remaining Rule 2 deviations will be cleaned up (`IPlatformUserModel`, `IScoreSubmissionBlocker`, and version installers moved completely under `Game/V1_40_8/`).
- Via an MSBuild property (e.g. `-p:GameVersion=1.40.8` / `-p:GameVersion=1.44.1`), only the matching adapter folder (`Game/V1_40_8/` or `Game/V1_44_1/`) is compiled and the corresponding `manifest.json` is generated.
- Checklist per new game version: [`docs/updating-game-version.md`](./updating-game-version.md).

### Quest (`1.40.8` + `1.45.3`)
- Controlled via CMake `-DXC_GAME_VERSION=1.40.8|1.45.3` + isolated QPM profile (`quest/xc-core/` for `1.40.8` with NDK r27d; `quest/xc-core/versions/1.45.3/` for `1.45.3` with NDK r29 & C++23), guarded by `XC_BS_1_45_3` and `src/quest/bs_compat.hpp`.
- **Optional mod integrations never become link dependencies of `libxc-core.so`.** Code that needs another mod's API lives in its own library that links against that mod and is loaded only when the mod is installed. The first one is the Qounters++ bridge: `quest/xc-qounters` builds `libxc-qounters.so` (its own QPM project), `quest/xc-core/build.sh` embeds it into the `1.40.8` `libxc-core.so`, and `src/quest/qounters_integration.cpp` unpacks it to the game's files directory and `dlopen`s it when Scotland2 reports a verified Qounters++. The two sides talk through a small C interface (`quest/xc-qounters/shared/xc/qounters/bridge_api.h`). Details and the reasons: [`features/qounters-live-ranking.md`](./features/qounters-live-ranking.md).
- **Key `1.40.8` → `1.45.3` Quest deltas handled:**
  - `beatsaber-hook 6.4.2` → `9.4.3` (`i2c` namespace, `flamingo`, `safe_ptr<T*, U>`, `by_ref<T>`, flattened `beatsaber-hook/shared/*` headers) bridged via `src/quest/bs_compat.hpp`.
  - Hooks are installed with `XC_INSTALL_HOOK` (`src/quest/safe_hook.hpp`), never `INSTALL_HOOK` directly. On `1.40.8` the hook library (And64InlineHook) corrupts or crashes on a method another mod already hooked: it relocates the first hook's `LDR X17, #8; BR X17; <64-bit target>` as instructions, and a target whose low word decodes as a PC-relative load makes it read a bogus address (start-up `SIGSEGV` in `memcpy`, depending on where the other mod was mapped). `XC_INSTALL_HOOK` detects that pattern (`shared/xc/core/hook_chain.hpp`, host-tested) and chains by swapping the target: the other mod's hook becomes XC's original. On `1.45.3` it is plain `INSTALL_HOOK`; `flamingo` chains hooks itself.
  - `web-utils 0.6.10` (`fmt 10` / NDK 27 conflict with `paper2_scotland2 4.8.0` `fmt 11`) replaced on `1.45.3` by pure Android JNI `java.net.HttpURLConnection` (supporting GET, POST, streaming download with progress/cancellation, cross-scheme redirects, and PUT upload with zero extra `.so` dependency).
  - `IPlatformUserModel` → `OculusStudios::Platform::Core::IPlatform` (`get_user()->get_userId()/get_displayName()`).
  - `BeatmapKey` value-type refactor (`BeatmapCharacteristic` enum + `GameplayType::BeatSaber` instead of `BeatmapCharacteristicSO*`), `IBeatSaberConnectedPlayer`, `GameMode::Solo` + 16-arg `StartStandardLevel` with `GameplayAdditionalInformation` + `StandardLevelScenesTransitionSetupData`, `TryStopStandardLevel()`, `PauseController::Resume()`, `IAudioTimeSource_State`, `TimeHelper::get_Time()`, 3-arg `SaberTrail::Setup(..., saberType)`, `VRPointer::ShowLastSelectedPointer()`, `LevelCompletionResultsBase` + `LevelScore`, Unity 6.3 `SceneHandle`, `LoadSceneParameters`, and 2-arg `ImageConversion::LoadImage`.
  5. Port to Quest `1.45.3` (adapter `game/v1_45_3/`).
