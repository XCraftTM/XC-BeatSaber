# Multi-Version & Quest Architecture (Crossplay)

> **Status:** Architecture decision made (Option A: unified UDP transport)  
> **Goal:** Unified server (`XC.Server`) with full crossplay between **PC** (`1.40.8`, `1.44.1`) and **Meta Quest** (`1.40.8`, `1.45.3`) for all XC modules (`XC.Core`, `XC.Multiplayer`, `XC.Voice`).

---

## 1. Target Platform Matrix

| Platform | Runtime / Language | Mod Stack | Target Versions |
|---|---|---|---|
| **PC (Windows/Proton)** | Mono / C# (`net472`) | BSIPA, SiraUtil, BSML, SongCore | **1.40.8** (active), **1.44.1** (planned) |
| **Meta Quest (Android ARM64)** | IL2CPP / **C++20** | Scotland2, `beatsaber-hook`, `custom-types`, `lapiz`, Quest-`bsml`, Quest-`songcore` | **1.40.8** (headset version, first), **1.45.3** (latest moddable version) |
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

### Quest (`1.40.8` → `1.45.3`)
- Same adapter pattern in C++ (`game/v1_40_8/`, `game/v1_45_3/`), controlled via CMake option `-DXC_GAME_VERSION=1.40.8` / `1.45.3` + separate `qpm.json`/build profiles.
- **Start with Quest `1.40.8`**, since this version is already installed on the headset and the game classes largely correspond to PC `1.40.8`.
- **Incremental port:**
  1. `xc-protocol` (C++ + Linux test vectors, verifiable without a Quest build)
  2. `xc-core` (ENet client, config, module system, XC menu)
  3. `xc-voice` (Opus + voice lobby – immediately testable with PC!)
  4. `xc-multiplayer` (lobby, BeatSaver/map share, synchronized solo start, avatars, spectate)
  5. Port to Quest `1.45.3` (adapter `game/v1_45_3/`).
