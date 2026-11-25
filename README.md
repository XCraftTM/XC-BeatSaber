# XC für Beat Saber

Modulares Mod-Framework **XC Core** mit dem ersten Modul **XC Multiplayer** und eigenem **XC Server**.
Zielversion: Beat Saber **1.40.8** (PC).

> Stand 0.1.0: Protokoll, Server, Bot-Client und der spielunabhängige Netzwerk-Client sind fertig und getestet.
> Die Spiel-Plugins (`XC.Core`, `XC.Multiplayer`) brauchen die Spiel-DLLs und sind noch nicht gebaut, siehe [`PLAN.md`](./PLAN.md).

## Schnellstart (ohne Spiel)

```bash
dotnet test XC.sln                                    # alle Tests (Protokoll + Server)
dotnet run --project src/XC.Server                    # Server: REST :5180, UDP :7650
dotnet run --project tools/XC.FakeClient -- --scenario smoke --bots 3   # automatische Testrunde
dotnet run --project tools/XC.FakeClient -- --bots 2                    # Bots bleiben online, Raum-Code wird angezeigt
docker build -f src/XC.Server/Dockerfile -t xc-server .
```

## Wegweiser
| Datei | Inhalt |
|---|---|
| [`AGENTS.md`](./AGENTS.md) | Verbindliche Regeln für Menschen und KIs |
| [`PLAN.md`](./PLAN.md) | Plan, Roadmap, aktueller Stand |
| [`docs/architecture.md`](./docs/architecture.md) | Aufbau, Datenflüsse |
| [`docs/protocol.md`](./docs/protocol.md) | Alle Pakete, Abläufe, REST |
| [`docs/server-operations.md`](./docs/server-operations.md) | Server betreiben (Docker, Ports, Proxy) |
| [`docs/game-hooks.md`](./docs/game-hooks.md) | Spiel-Berührungspunkte (noch unverifiziert) |
| [`docs/version-matrix.md`](./docs/version-matrix.md) | Spielversion ↔ Abhängigkeiten |

## Lizenzen
Eigener Code: noch festzulegen. `third_party/LiteNetLib`: MIT (siehe `third_party/LiteNetLib/LICENSE.txt`).
