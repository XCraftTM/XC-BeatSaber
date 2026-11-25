# Architektur

Überblick siehe [`PLAN.md` §3](../PLAN.md#3-architektur). Diese Datei beschreibt den **gebauten** Stand.

## Projekte

| Projekt | Ziel | Abhängigkeiten | Status |
|---|---|---|---|
| `third_party/LiteNetLib` → `XC.LiteNetLib.dll` | net472, netstandard2.0 | – | ✅ baut |
| `src/XC.Protocol` | netstandard2.0 | – | ✅ fertig, getestet |
| `src/XC.Server` | net10.0 | Protocol, XC.LiteNetLib | ✅ fertig, getestet |
| `src/XC.Core` | net472 (BSIPA-Plugin) | Protocol, XC.LiteNetLib, Spiel, BSIPA, SiraUtil, BSML | 🟡 baut: Modulsystem, XC-Menü (Modul-Liste), Config, Netzwerk-Client. Nicht im Spiel getestet |
| `src/XC.Sample` | net472 (BSIPA-Plugin) | XC.Core | 🟡 baut, Beispielmodul |
| `src/XC.Multiplayer` | net472 (BSIPA-Plugin) | XC.Core.Api | ⏳ |
| `tools/XC.FakeClient` | net10.0 | Protocol, XC.LiteNetLib, **verlinkte Dateien aus XC.Core** | ✅ |
| `tests/*` | net10.0, xUnit | – | ✅ |

### Verlinkte Client-Dateien
`src/XC.Core/Networking/**` und `src/XC.Core/Time/LocalClock.cs` enthalten **keine** Spiel- oder Unity-Typen. Sie werden per `<Compile Include … Link=…>` zusätzlich in `XC.FakeClient` und `XC.Server.Tests` kompiliert.
Damit testen Bots und Tests **exakt den Code, den das Spiel nutzt**. Regel: In diese Ordner kommen keine Spiel-Abhängigkeiten. Spielnahe Teile (z. B. Unity-Update-Schleife, SiraLog-Adapter) kommen in andere Ordner von XC.Core.

## Server-Aufbau

```
UdpTransport (BackgroundService, LiteNetLib)        HttpEndpoints (Minimal API)
   │  OnConnected / OnPacket / OnDisconnected / Tick      │ CreateRoom / GetRoomSummary / GetCounts
   └──────────────────────────┬───────────────────────────┘
                         ServerHub   ← ein Lock für alles (einfach + sicher bei kleinem Verkehr)
                     Sessions · Handshake · Rate-Limit · Routing
                              │
                        RoomRegistry ── Room (Mitglieder, Host, Lobby)
                                           └─ RoundCoordinator (Loading → Playing → Results)
                              │
                         IPacketSink  ← von UdpTransport implementiert, in Tests RecordingSink
```

- Die Spiellogik kennt keine Sockets (`IPacketSink`) und keine echte Uhr (`IServerClock`). Deshalb sind alle Abläufe deterministisch testbar (`tests/XC.Server.Tests`).
- Alle LiteNetLib-Aufrufe laufen im Poll-Thread des Transports. HTTP-Threads verändern nur Zustand (Raum anlegen) und senden nichts.
- Ein Paket-Handler, der eine Exception wirft, wird geloggt; der Absender bekommt `ErrorCode.Unknown`, der Server läuft weiter.

## Zeit
- Server: `SystemServerClock` = Unix-ms beim Start + `Stopwatch` (springt nie).
- Client: `LocalClock` (Stopwatch) + `ClockSyncEstimator` → `ServerTimeMs`.
- Gemessen (localhost, Docker): Streuung des Offsets 6–7 ms, Start-Versatz der Bots 0–5 ms (begrenzt durch deren 5-ms-Schleife).
