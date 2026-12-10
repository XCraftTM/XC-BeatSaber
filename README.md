# XC für Beat Saber

Modulares Mod-Framework **XC Core** mit **XC Multiplayer**, eigenem **XC Server** und geplantem **XC Voice**.
Zielversionen: PC **1.40.8** (aktiv) & **1.44.1** (geplant) · Meta Quest **1.40.8** & **1.45.3** (geplant).

> Stand 0.1.0: Multiplayer-MVP läuft im Spiel (automatisch getestet im Homelab, fpfc): Lobby, Raum-Code, Song-Auswahl, BeatSaver-Download, synchroner Start, Live-Rangliste, Ergebnisse, Pause-Resync, Einsteigen, Lobby-Musik, Raum-Regeln. **In VR noch nicht getestet.** Details: [`PLAN.md`](./PLAN.md), [`docs/test-harness.md`](./docs/test-harness.md).

## Schnellstart (ohne Spiel)

```bash
dotnet test XC.NoGame.slnf                            # alle Tests (Protokoll + Server), ohne Spiel
dotnet build XC.sln                                   # inkl. Spiel-Plugins (braucht BeatSaberDir, siehe AGENTS.md 4.1)
dotnet run --project src/XC.Server                    # Server: REST :5180, UDP :7650
dotnet run --project tools/XC.FakeClient -- --scenario smoke --bots 3   # automatische Testrunde
dotnet run --project tools/XC.FakeClient -- --bots 2                    # Bots bleiben online, Raum-Code wird angezeigt
docker build -f src/XC.Server/Dockerfile -t xc-server .
```

## Für Spieler (Release-Zip)
```bash
python3 tools/scripts/package_release.py    # → /home/CodeProjects/dist/XC-<version>-BeatSaber-1.40.8.zip
```
Inhalt: `Plugins/XC.Core.dll`, `Plugins/XC.Multiplayer.dll`, `Libs/XC.Protocol.dll`, `Libs/XC.LiteNetLib.dll`, Installationsanleitung. **Nie** enthalten: `XC.TestHarness` (nur Entwicklung), `XC.Sample`.

## Wegweiser
| Datei | Inhalt |
|---|---|
| [`AGENTS.md`](./AGENTS.md) | Verbindliche Regeln für Menschen und KIs |
| [`PLAN.md`](./PLAN.md) | Plan, Roadmap, aktueller Stand |
| [`docs/architecture.md`](./docs/architecture.md) | Aufbau, Datenflüsse |
| [`docs/protocol.md`](./docs/protocol.md) | Alle Pakete, Abläufe, REST |
| [`docs/server-operations.md`](./docs/server-operations.md) | Server betreiben (Docker, Ports, Proxy) |
| [`docs/game-hooks.md`](./docs/game-hooks.md) | Verifizierte Spiel-Berührungspunkte (1.40.8) |
| [`docs/version-matrix.md`](./docs/version-matrix.md) | Spielversion ↔ Abhängigkeiten (PC & Quest) |
| [`docs/features/voice-chat.md`](./docs/features/voice-chat.md) | Spezifikation für das spielweite Voice-Chat-Modul (`XC.Voice`) |
| [`docs/quest-architecture.md`](./docs/quest-architecture.md) | Quest-Port (`1.40.8`, `1.45.3`), PC `1.44.1` & Crossplay-Transport (ENet) |
| [`docs/windows-dev.md`](./docs/windows-dev.md) | Weiterentwickeln auf dem Windows-PC (Einrichtung, Prompt für Claude Code, VR-Testliste) |

## Lizenzen
Eigener Code: noch festzulegen. `third_party/LiteNetLib`: MIT (siehe `third_party/LiteNetLib/LICENSE.txt`).
