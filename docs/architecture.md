# Architecture

For an overview, see [`PLAN.md` §3](../PLAN.md#3-architecture). This file describes the **implemented** state.

## Projects

| Project | Target | Dependencies | Status |
|---|---|---|---|
| `third_party/enet/` | C + C# (MIT) | – | ✅ `enet.h` for Quest C++ parity + `ENet.cs` (`xc_enet`) to avoid conflicting with Beat Saber's own `enet.dll` |
| `src/XC.Protocol` | netstandard2.0 | – | ✅ 55 packets (incl. Voice 90–96), 28 models, 254 tests |
| `src/XC.Server` | net10.0 | Protocol, `ENet-CSharp` | ✅ complete (incl. `VoiceChannelRegistry` SFU), 115 tests, Docker image |
| `src/XC.Core` | net472 (BSIPA plugin) | Protocol, `ENet-CSharp`, Game, BSIPA, SiraUtil, BSML | 🟢 runs in-game (1.40.8, fpfc), incl. `IXcRoomContext` |
| `src/XC.Sample` | net472 (BSIPA plugin) | XC.Core | 🟡 builds, sample module |
| `src/XC.Multiplayer` | net472 (BSIPA plugin) | XC.Core, XC.Protocol, Game | 🟢 runs in-game (1.40.8, fpfc), 18 scenarios passing |
| `src/XC.Voice` | net472 (BSIPA plugin) | XC.Core, XC.Protocol, `Concentus 2.2.3`, Game | 🟢 runs in-game (1.40.8, fpfc, `voice-chat` passing); VR audio test pending |
| `tools/XC.FakeClient` | net10.0 | Protocol, `ENet-CSharp`, `Concentus`, **linked files from XC.Core & XC.Voice** | ✅ `idle`, `smoke`, `--note-map`, `--share-map`, `--voice-code` / `--voice-tone` |
| `tools/XC.TestHarness` | net472 (BSIPA plugin) | Game, BSIPA, SiraUtil | ✅ automated game tests only (never included in release zip) |
| `tests/*` | net10.0, xUnit | – | ✅ 369 tests |
| `quest/*` | C++20 (ARM64) | `third_party/enet/enet.h`, `libopus` | 📋 specified (`docs/quest-architecture.md`, Phase 14) |

### Linked Client Files
`src/XC.Core/Networking/**` and `src/XC.Core/Time/LocalClock.cs` contain **no** game or Unity types. They are also compiled into `XC.FakeClient` and `XC.Server.Tests` via `<Compile Include … Link=…>`.
This ensures bots and tests exercise **the exact code the game uses**. Rule: no game dependencies go into these folders. Game-facing parts (e.g. Unity update loop, SiraLog adapter) belong in other folders of XC.Core.

## Server Architecture

```
UdpTransport (BackgroundService, ENet)              HttpEndpoints (Minimal API, rate limits)
   │  OnConnected / OnPacket / OnDisconnected / Tick      │ /status · /rooms · /quickplay · /maps/{hash}
   └──────────────────────────┬───────────────────────────┘
                         ServerHub   ← one lock for everything (simple + safe at low traffic)
                     Sessions · Handshake · Rate-Limit · Routing · MapShareStore
                              ├── VoiceChannelRegistry ── VoiceChannel (Opus SFU relay, independent of rooms)
                              │
                        RoomRegistry ── Room (members, host, lobby, song modes, VoiceToken)
                                           ├─ QuickPlayCoordinator (song pool, auto-start)
                                           ├─ StartSequence (WaitingForMaps → Countdown)
                                           └─ RoundCoordinator (Loading → Playing → Results)
                              │
                         IPacketSink  ← implemented by UdpTransport, RecordingSink in tests
```

- The game logic has no knowledge of sockets (`IPacketSink`) or the real clock (`IServerClock`). This makes all flows deterministically testable (`tests/XC.Server.Tests`).
- All mutations run under `ServerHub._gate`; `UdpTransport` additionally synchronizes outgoing encodes via `_encodeGate`, so `AcceptSharedMap` (HTTP thread) can also safely notify waiting players.
- Any packet handler that throws an exception is logged; the sender receives `ErrorCode.Unknown`, and the server keeps running.

## Time
- Server: `SystemServerClock` = Unix ms at startup + `Stopwatch` (never jumps).
- Client: `LocalClock` (Stopwatch) + `ClockSyncEstimator` → `ServerTimeMs`.
- Measured (localhost, Docker): offset spread 6–7 ms, bot start offset 0–5 ms (bounded by their 5 ms loop).
