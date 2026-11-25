# Feature: XC Multiplayer im Spiel (MVP)

**Status:** umgesetzt, automatisch getestet (`tools/harness/scenarios/mp-round.json`, fpfc im Homelab). In VR noch nicht getestet.

## Ablauf
1. XC-Menü → **Multiplayer**. Server-URL aus `UserData/XC/XC.Multiplayer.json` (`ServerUrl`, Standard `http://127.0.0.1:5180`).
2. **Create room** (REST `POST /rooms`, dann UDP mit Host-Key) oder **Room code** eingeben + **Join room**.
3. Lobby: Spielerliste (★ = Host, ready, Map-Status, Live-Score), gewählter Song, Knöpfe *Select song* (Host), *Ready/Unready*, *Leave*, *Start*/*Force start* (Host).
4. *Select song*: Liste aller installierten **und besessenen** Levels (OST, Extras, gekaufte DLC, Custom). Schwierigkeit oben wählen; fehlt sie, wird die nächstliegende genommen.
5. Bei `LoadLevel` startet XC das Level als normales Solo-Level mit den Raum-Modifiern. Sobald das Spiel die Musik starten will, **hält** `SongStartGate` sie an (Patch auf `GameSongController.StartSong`) und meldet `LevelLoaded`.
6. Zur Serverzeit `StartTimeServerMs` wird die Musik freigegeben; eine Verspätung (Frame-Raster) wird durch Vorspulen ausgeglichen. Gemessen: 11 ms Verspätung, ausgeglichen.
7. Live-Scores mit `ScoreSendRateHz` (Standard 4). Ergebnis nach Rückkehr ins Menü; Ergebnisse erscheinen in der Lobby.
8. **Pause (E3):** erlaubt. Nach dem Fortsetzen springt der Song auf die gemeinsame Position (`ISongStartGate.Resync`), der Score-Upload wird für diese Runde gesperrt. **Neustart** im Pausenmenü: Das Level startet neu und springt sofort auf die gemeinsame Position (kein zweites `LevelLoaded`).
9. Room-Modifier: bisher nur **No Fail** (Schalter in der Song-Auswahl).
10. Score-Upload: nur wenn der Raum es erlaubt (`AllowScoreSubmission`, E4), sonst SiraUtil-Submission-Ticket.

## Aufbau
| Teil | Kontext | Klasse |
|---|---|---|
| Sitzung (Verbindung, Raum, Runde) | App | `Session/MultiplayerSession` (+ `SessionPacketHandler`, `RoomModel`, `ActiveRound`) |
| UI | Menü | `UI/MultiplayerFlowCoordinator`, `MultiplayerViewController`, `LevelPickerViewController` |
| Level starten, Ergebnis melden | Menü | `Lobby/RoundLauncher` → `ILevelLauncher` |
| Map-Status melden | Menü | `Lobby/MapAvailabilityReporter` → `ILevelCatalog` |
| Synchroner Start, Live-Scores | Level | `Gameplay/RoundGameplayController` → `ISongStartGate`, `IScoreSource` |
| Spiel-Adapter 1.40.8 | – | `Game/V1_40_8/*` (siehe game-hooks.md) |

## Offen
- Fehlende Custom-Maps von BeatSaver laden (aktuell: Map-Status „Unavailable").
- Live-Score-Anzeige im Level (HUD), schönerer Ergebnis-Screen.
- Raumeinstellungen in der UI (Ergebnis-Wartezeit, Score-Upload).
