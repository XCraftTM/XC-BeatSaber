# Feature: XC Multiplayer im Spiel (MVP)

**Status:** umgesetzt, automatisch getestet (`tools/harness/scenarios/mp-round.json`, fpfc im Homelab). In VR noch nicht getestet.

## Ablauf (UI wie der Vanilla-Multiplayer)
1. XC-Menü → **Multiplayer**: der Original-Auswahlbildschirm mit *Create Server* und *Join via Code* (Quick Play/Server-Browser ausgeblendet). Server-URL aus `UserData/XC/XC.Multiplayer.json` (`ServerUrl`).
2. *Create Server* (REST `POST /rooms`, dann UDP mit Host-Key) bzw. *Join via Code* → Original-Code-Eingabe. Während der Verbindung: „Connecting“-Ansicht, bei Fehlern Meldung + *Back*.
3. **Lobby** wie im Original: Mitte `LobbySetupViewController` (Song-Leiste mit Cover, Modifier, *Start* für den Host bzw. *Ready/Unready*), links *Player Options*, rechts die Original-Spielerliste (Häkchen = ready, Host kann kicken, Regelverletzer rot), unten die XC-Leiste (Raum-Code, Ping, *Join round*, *Room settings*, *Leave*). Titel: `XC Multiplayer · <Code>`. Zurück-Knopf fragt vor dem Verlassen nach.
4. **Vorschläge wie im Original:** Gäste klicken auf die Song- bzw. Modifier-Leiste und schlagen über den Original-Song-Browser bzw. die Modifier-Auswahl etwas vor. Die Original-Spielerliste zeigt pro Spieler *Suggested Beatmap* und *Suggested Modifiers*; der Host übernimmt sie mit den Knöpfen der Zeile.
5. Host klickt auf die Song-Leiste → **Original-Song-Browser** (alle Songs inkl. Custom, Aktion *Select*). Klick auf die Modifier-Leiste → **Original-Modifier-Auswahl** (Übernahme mit Zurück). *Start* des Hosts startet mit allen, die die Map haben (wie im Original, entspricht Force Start #1).
5. Bei `LoadLevel` startet XC das Level als normales Solo-Level mit den Raum-Modifiern. Sobald das Spiel die Musik starten will, **hält** `SongStartGate` sie an (Patch auf `GameSongController.StartSong`) und meldet `LevelLoaded`.
6. Zur Serverzeit `StartTimeServerMs` wird die Musik freigegeben; eine Verspätung (Frame-Raster) wird durch Vorspulen ausgeglichen. Gemessen: 11 ms Verspätung, ausgeglichen.
7. Live-Scores mit `ScoreSendRateHz` (Standard 4). Im Level zeigt ein schwebendes Panel links (`Gameplay/LiveScoreboard`, BSML FloatingScreen) die Rangliste: Platz, Name, Score, Accuracy, Combo. Ergebnis nach Rückkehr ins Menü; Ergebnisse erscheinen in der Lobby.
8. **Fehlende Custom-Maps** (`custom_level_<HASH>`) lädt XC automatisch von BeatSaver (`api.beatsaver.com/maps/hash/…`), entpackt sie nach `Beat Saber_Data/CustomLevels/<key> (<Song> - <Mapper>)` (Zip-Slip-geschützt, max. 200 MB), lässt SongCore neu scannen und meldet dann `Ready`. Während des Downloads zeigt die Lobby `map Downloading`; scheitert er, `Unavailable`. OST/DLC werden nie geladen, nur auf Besitz geprüft.
9. **Pause (E3):** erlaubt. Nach dem Fortsetzen springt der Song auf die gemeinsame Position (`ISongStartGate.Resync`), der Score-Upload wird für diese Runde gesperrt. **Neustart** im Pausenmenü: Das Level startet neu und springt sofort auf die gemeinsame Position (kein zweites `LevelLoaded`).
10. **Ergebnis-Screen** (#2): der Original-Multiplayer-Ergebnisbildschirm (Rangliste mit Score und Rang, *Continue* zurück zur Lobby, *Exit* verlässt den Raum). Accuracy/Misses zeigt er nicht (Original-Layout); die Live-Rangliste im Level zeigt sie. Kommen die Ergebnisse, während man noch im Level ist, erscheinen sie nach der Rückkehr ins Menü.
11. **Raum-Einstellungen** (nur Host, *Room settings* in der XC-Leiste, als Modal): *Results wait (s)* (0–120), *Allow leaderboard upload* (E4), *Forbidden mods* (#5). Der Server begrenzt die Werte und bestätigt sie allen.
12. **Einsteigen (#6):** Läuft eine Runde ohne einen, zeigt die Lobby *Join round*. XC startet das Level als Practice bei *aktuelle Position + `JumpInLoadBufferSec`* (Standard 6 s) und gibt den Song frei, sobald die Runde die tatsächliche Startposition des Levels erreicht (Practice beginnt 1 s früher, daher aus `AudioTimeSyncController.startSongTime` gelesen). Gemessen: 0 ms Versatz. Score-Upload aus.
13. **Soft-Disable (#5):** Für bekannte Mods hat XC Adapter, die den Mod in XC-Runden abschalten, ohne dass man ihn deinstallieren muss (bisher: **IntroSkip**, Harmony-Prefix auf dessen Gameplay-Installer). Solche Mods meldet XC dem Server nicht. Verbietet der Raum sie, neutralisiert XC sie (Log: „IntroSkip is disabled for this XC room“), statt den Spieler zu blockieren. Clients ohne Adapter (andere Versionen, Bots) werden weiterhin blockiert.
13b. **Raum-Regeln (#5):** Der Client meldet seine aktiven BSIPA-Mods (`ClientMods`). Der Host trägt unter *Forbidden mods* Plugin-IDs ein (kommagetrennt, z. B. `IntroSkip`). Spieler mit verbotenen Mods werden rot markiert, können nicht „ready" werden (Fehlermeldung nennt die Mods) und werden bei Force Start nicht mitgenommen.
14. **Lobby-Musik (#4):** Läuft eine Runde ohne einen (und man ist im Menü), spielt der Menü-Vorschau-Player den Song an der aktuellen Rundenposition (`Lobby/LobbyMusicController` → `ILobbyMusic`/`SongPreviewPlayer.CrossfadeTo`). Startet erst, wenn die Uhr synchron ist. Lautstärke `LobbyMusicVolume` (0–1, 0 = aus) in `XC.Multiplayer.json`. Nur bei normaler Song-Geschwindigkeit. Gemessen: Position 8,9 s bei ~9 s Rundenzeit.
15. **Avatare (Phase 5):** Kopf (Hauptkamera) und Hände (`VRController`) werden mit `PoseSendRateHz` (30) gesendet (`Avatars/PoseSender`, App-weit). `Avatars/AvatarRenderer` zeigt die anderen als leuchtende Säbel + Kopf-Würfel + Namensschild: in der Lobby im Ring um den Spieler außerhalb der Menü-Bildschirme (ab ±80°, 4 m), im Level links/rechts neben der Strecke (±3,4 m, 2 m nach vorne). Glättung 15/s, nach 3 s ohne Daten ausgeblendet. Abschaltbar: `ShowAvatars` in `XC.Multiplayer.json`.
16. **Zuschauen (#3, Stufe A):** Läuft eine Runde ohne einen, bietet die XC-Leiste *Spectate*. Das Level startet lokal (Practice ab aktueller Position wie beim Einsteigen) im Zen-Modus (keine Noten) mit No Fail; eigene Säbel werden ausgeblendet. Der beobachtete Spieler steht als Avatar vorne-links (man schaut von hinten-rechts zu), die Live-Rangliste hebt ihn hervor, ein Panel (*Previous*/*Next*) wechselt den Spieler. Der Server weiß nichts davon (Zuschauer sind keine Teilnehmer). Pause → *Menu* beendet das Zuschauen.
    **Stufe B (offen):** echtes Live-Replay mit Noten: Noten-Ereignisse (Treffer/Miss) des Zielspielers streamen und auf die lokal gespawnten Noten anwenden, inkl. Spieler-Einstellungen (NJS, Linkshänder, Höhe) und ~120 ms Puffer.
17. Room-Modifier: bisher nur **No Fail** (Schalter in der Song-Auswahl).
18. Score-Upload: nur wenn der Raum es erlaubt (`AllowScoreSubmission`, E4), sonst SiraUtil-Submission-Ticket.

## Aufbau
| Teil | Kontext | Klasse |
|---|---|---|
| Sitzung (Verbindung, Raum, Runde) | App | `Session/MultiplayerSession` (+ `SessionPacketHandler`, `RoomModel`, `ActiveRound`) |
| UI | Menü | `Game/V1_40_8/Ui/XcLobbyFlowCoordinator` (+ `LobbyPresenter`, `XcLevelSelectionFlowCoordinator`, `ResultsDataBuilder`, Patch `ServerPlayerListPatch`), BSML: `UI/LobbyInfoViewController`, `UI/StatusViewController` |
| Level starten, Ergebnis melden | Menü | `Lobby/RoundLauncher` → `ILevelLauncher` |
| Map-Status melden | Menü | `Lobby/MapAvailabilityReporter` → `ILevelCatalog` |
| Synchroner Start, Live-Scores | Level | `Gameplay/RoundGameplayController` → `ISongStartGate`, `IScoreSource` |
| Spiel-Adapter 1.40.8 | – | `Game/V1_40_8/*` (siehe game-hooks.md) |

## Offen
