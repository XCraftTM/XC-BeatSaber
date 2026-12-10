# Architektur

Überblick siehe [`PLAN.md` §3](../PLAN.md#3-architektur). Diese Datei beschreibt den **gebauten** Stand.

## Projekte

| Projekt | Ziel | Abhängigkeiten | Status |
|---|---|---|---|
| `third_party/enet/` | C + C# (MIT) | – | ✅ `enet.h` für Quest-C++-Parität + `ENet.cs` (`xc_enet`) gegen Konflikt mit Beat Sabers eigenem `enet.dll` |
| `src/XC.Protocol` | netstandard2.0 | – | ✅ 55 Pakete (inkl. Voice 90–96), 28 Modelle, 254 Tests |
| `src/XC.Server` | net10.0 | Protocol, `ENet-CSharp` | ✅ fertig (inkl. `VoiceChannelRegistry` SFU), 115 Tests, Docker-Image |
| `src/XC.Core` | net472 (BSIPA-Plugin) | Protocol, `ENet-CSharp`, Spiel, BSIPA, SiraUtil, BSML | 🟢 läuft im Spiel (1.40.8, fpfc), inkl. `IXcRoomContext` |
| `src/XC.Sample` | net472 (BSIPA-Plugin) | XC.Core | 🟡 baut, Beispielmodul |
| `src/XC.Multiplayer` | net472 (BSIPA-Plugin) | XC.Core, XC.Protocol, Spiel | 🟢 läuft im Spiel (1.40.8, fpfc), 18 Szenarien grün |
| `src/XC.Voice` | net472 (BSIPA-Plugin) | XC.Core, XC.Protocol, `Concentus 2.2.3`, Spiel | 🟢 läuft im Spiel (1.40.8, fpfc, `voice-chat` grün); VR-Audio-Test offen |
| `tools/XC.FakeClient` | net10.0 | Protocol, `ENet-CSharp`, `Concentus`, **verlinkte Dateien aus XC.Core & XC.Voice** | ✅ `idle`, `smoke`, `--note-map`, `--share-map`, `--voice-code` / `--voice-tone` |
| `tools/XC.TestHarness` | net472 (BSIPA-Plugin) | Spiel, BSIPA, SiraUtil | ✅ nur für automatische Spieltests (nie im Release-Zip) |
| `tests/*` | net10.0, xUnit | – | ✅ 369 Tests |
| `quest/*` | C++20 (ARM64) | `third_party/enet/enet.h`, `libopus` | 📋 spezifiziert (`docs/quest-architecture.md`, Phase 14) |

### Verlinkte Client-Dateien
`src/XC.Core/Networking/**` und `src/XC.Core/Time/LocalClock.cs` enthalten **keine** Spiel- oder Unity-Typen. Sie werden per `<Compile Include … Link=…>` zusätzlich in `XC.FakeClient` und `XC.Server.Tests` kompiliert.
Damit testen Bots und Tests **exakt den Code, den das Spiel nutzt**. Regel: In diese Ordner kommen keine Spiel-Abhängigkeiten. Spielnahe Teile (z. B. Unity-Update-Schleife, SiraLog-Adapter) kommen in andere Ordner von XC.Core.

## Server-Aufbau

```
UdpTransport (BackgroundService, ENet)              HttpEndpoints (Minimal API, Rate-Limits)
   │  OnConnected / OnPacket / OnDisconnected / Tick      │ /status · /rooms · /quickplay · /maps/{hash}
   └──────────────────────────┬───────────────────────────┘
                         ServerHub   ← ein Lock für alles (einfach + sicher bei kleinem Verkehr)
                     Sessions · Handshake · Rate-Limit · Routing · MapShareStore
                              ├── VoiceChannelRegistry ── VoiceChannel (Opus SFU-Relay, unabhängig von Räumen)
                              │
                        RoomRegistry ── Room (Mitglieder, Host, Lobby, Song-Modi, VoiceToken)
                                           ├─ QuickPlayCoordinator (Song-Pool, Auto-Start)
                                           ├─ StartSequence (WaitingForMaps → Countdown)
                                           └─ RoundCoordinator (Loading → Playing → Results)
                              │
                         IPacketSink  ← von UdpTransport implementiert, in Tests RecordingSink
```

- Die Spiellogik kennt keine Sockets (`IPacketSink`) und keine echte Uhr (`IServerClock`). Deshalb sind alle Abläufe deterministisch testbar (`tests/XC.Server.Tests`).
- Alle Mutationen laufen unter `ServerHub._gate`; `UdpTransport` synchronisiert ausgehende Encodes zusätzlich per `_encodeGate`, sodass auch `AcceptSharedMap` (HTTP-Thread) wartende Spieler sicher benachrichtigen kann.
- Ein Paket-Handler, der eine Exception wirft, wird geloggt; der Absender bekommt `ErrorCode.Unknown`, der Server läuft weiter.

## Zeit
- Server: `SystemServerClock` = Unix-ms beim Start + `Stopwatch` (springt nie).
- Client: `LocalClock` (Stopwatch) + `ClockSyncEstimator` → `ServerTimeMs`.
- Gemessen (localhost, Docker): Streuung des Offsets 6–7 ms, Start-Versatz der Bots 0–5 ms (begrenzt durch deren 5-ms-Schleife).
