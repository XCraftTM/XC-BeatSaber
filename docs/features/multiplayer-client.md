# Feature: XC Multiplayer im Spiel (MVP)

**Status:** umgesetzt, automatisch getestet (`tools/harness/scenarios/mp-round.json`, fpfc im Homelab). In VR noch nicht getestet.

## Ablauf
1. XC-Menü → **Multiplayer**. Server-URL aus `UserData/XC/XC.Multiplayer.json` (`ServerUrl`, Standard `http://127.0.0.1:5180`).
2. **Create room** (REST `POST /rooms`, dann UDP mit Host-Key) oder **Room code** eingeben + **Join room**.
3. Lobby: Spielerliste (★ = Host, ready, Map-Status, Live-Score), gewählter Song, Knöpfe *Select song* (Host), *Ready/Unready*, *Leave*, *Start*/*Force start* (Host).
4. *Select song*: Liste aller installierten **und besessenen** Levels (OST, Extras, gekaufte DLC, Custom). Schwierigkeit oben wählen; fehlt sie, wird die nächstliegende genommen.
5. Bei `LoadLevel` startet XC das Level als normales Solo-Level mit den Raum-Modifiern. Sobald das Spiel die Musik starten will, **hält** `SongStartGate` sie an (Patch auf `GameSongController.StartSong`) und meldet `LevelLoaded`.
6. Zur Serverzeit `StartTimeServerMs` wird die Musik freigegeben; eine Verspätung (Frame-Raster) wird durch Vorspulen ausgeglichen. Gemessen: 11 ms Verspätung, ausgeglichen.
7. Live-Scores mit `ScoreSendRateHz` (Standard 4). Im Level zeigt ein schwebendes Panel links (`Gameplay/LiveScoreboard`, BSML FloatingScreen) die Rangliste: Platz, Name, Score, Accuracy, Combo. Ergebnis nach Rückkehr ins Menü; Ergebnisse erscheinen in der Lobby.
8. **Fehlende Custom-Maps** (`custom_level_<HASH>`) lädt XC automatisch von BeatSaver (`api.beatsaver.com/maps/hash/…`), entpackt sie nach `Beat Saber_Data/CustomLevels/<key> (<Song> - <Mapper>)` (Zip-Slip-geschützt, max. 200 MB), lässt SongCore neu scannen und meldet dann `Ready`. Während des Downloads zeigt die Lobby `map Downloading`; scheitert er, `Unavailable`. OST/DLC werden nie geladen, nur auf Besitz geprüft.
9. **Pause (E3):** erlaubt. Nach dem Fortsetzen springt der Song auf die gemeinsame Position (`ISongStartGate.Resync`), der Score-Upload wird für diese Runde gesperrt. **Neustart** im Pausenmenü: Das Level startet neu und springt sofort auf die gemeinsame Position (kein zweites `LevelLoaded`).
10. **Ergebnis-Screen** (#2): eigene Ansicht mit Rangfolge, Accuracy, Misses, Combo und Status; ein Klick auf *Back to lobby*. Kommen die Ergebnisse, während man noch im Level ist, erscheinen sie nach der Rückkehr ins Menü.
11. **Raum-Einstellungen** (nur Host, in der Lobby): *Results wait (s)* (0–120) und *Allow leaderboard upload* (E4). Der Server begrenzt die Werte und bestätigt sie allen.
12. **Einsteigen (#6):** Läuft eine Runde ohne einen, zeigt die Lobby *Join round*. XC startet das Level als Practice bei *aktuelle Position + `JumpInLoadBufferSec`* (Standard 6 s) und gibt den Song frei, sobald die Runde die tatsächliche Startposition des Levels erreicht (Practice beginnt 1 s früher, daher aus `AudioTimeSyncController.startSongTime` gelesen). Gemessen: 0 ms Versatz. Score-Upload aus.
13. **Raum-Regeln (#5):** Der Client meldet seine aktiven BSIPA-Mods (`ClientMods`). Der Host trägt unter *Forbidden mods* Plugin-IDs ein (kommagetrennt, z. B. `IntroSkip`). Spieler mit verbotenen Mods werden rot markiert, können nicht „ready" werden (Fehlermeldung nennt die Mods) und werden bei Force Start nicht mitgenommen.
14. **Lobby-Musik (#4):** Läuft eine Runde ohne einen (und man ist im Menü), spielt der Menü-Vorschau-Player den Song an der aktuellen Rundenposition (`Lobby/LobbyMusicController` → `ILobbyMusic`/`SongPreviewPlayer.CrossfadeTo`). Startet erst, wenn die Uhr synchron ist. Lautstärke `LobbyMusicVolume` (0–1, 0 = aus) in `XC.Multiplayer.json`. Nur bei normaler Song-Geschwindigkeit. Gemessen: Position 8,9 s bei ~9 s Rundenzeit.
15. Room-Modifier: bisher nur **No Fail** (Schalter in der Song-Auswahl).
16. Score-Upload: nur wenn der Raum es erlaubt (`AllowScoreSubmission`, E4), sonst SiraUtil-Submission-Ticket.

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
