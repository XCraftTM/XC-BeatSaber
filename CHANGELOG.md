# Changelog

## [Unveröffentlicht] – 0.1.0
### Behoben
- `LocalClock` lief auf Linux nach ~107 Tagen Uptime über (negative Zeit): Bots schickten keine Live-Scores. Jetzt überlauffreie Umrechnung + Tests.

### Neu
- Original-Avatare: andere Spieler erscheinen mit ihrem im Spiel eingestellten Avatar (Pakete `SetAvatarLook` 7, `PlayerAvatarLook` 35).
- Vorschläge wie im Original: Gäste schlagen Song/Modifier vor (Pakete `Suggest` 33, `PlayerSuggestion` 34), der Host übernimmt sie in der Spielerliste.
- Ergebnis-Screen: doppeltes „Results“ (Titelleiste + Ansicht) behoben.
- `deploy/docker-compose.yml` für den Rootserver, Kompatibilitätstests mit 13 Fremd-Mods.
- Soft-Disable-Adapter für IntroSkip (#5): wird in Räumen, die es verbieten, automatisch abgeschaltet statt zu blockieren.
- Zuschauen (#3, Stufe A): Runde ohne Noten beobachten, Avatar des Zielspielers vorne-links, Umschalten.
- Avatare (Phase 5): Pakete `PoseUpdate` (69) / `PlayerPose` (70), Säbel/Kopf/Namensschild in Lobby und Level.
- **UI im Stil des Original-Spiels:** Multiplayer nutzt die Original-Bildschirme (Auswahl, Code-Eingabe, Lobby, Spielerliste, Song-Browser, Modifier, Ergebnisse) mit XC-Daten; XC-Menü mit Modul-Panels.
- Live-Rangliste im Level (schwebendes Panel).
- Lobby-Musik (#4): Song der laufenden Runde an der Rundenposition im Menü.
- Raum-Regeln (#5): Pakete `ClientMods` (6) und `RoomRules` (32), `RoomState` v2 und `PlayerStateChanged` v2 (erste echte Versionserhöhung inkl. Tests für alte Versionen), `ErrorCode.ForbiddenMods`. Max. Paketgröße 32 KB.
- Einsteigen in laufende Runden (#6): Paket `JoinRound` (68), Practice-Start mit exakter Freigabe.
- Ergebnis-Screen mit „Back to lobby“, Raum-Einstellungen für den Host.
- `tools/scripts/check_name_clashes.py`: findet Typnamen, die von globalen Spiel-Typen überdeckt werden.
- `XC.Protocol`: Binär-Serialisierung (`XcWriter`/`XcReader`, Bounds-Checks), 25 Pakete (Handshake, Zeit-Sync, Lobby, Runde), Modelle, `ClockSyncEstimator`.
- `XC.Server` (.NET 10): REST (`/status`, `/rooms`, `/rooms/{code}`), UDP-Transport (LiteNetLib), Räume mit Host-Rechten, Kick, Host-Übergabe, Level-Auswahl, Ready, Runden-Ablauf mit synchronem Start, Live-Score-Relay, Ergebnissen, **Force Start (#1)** und **sofort zurück zur Lobby (#2)**, Rate-Limits, Docker-Image.
- `XC.Core/Networking` + `Time`: spielunabhängiger Client (`XcConnection`) mit Handshake und Zeit-Sync.
- `XC.FakeClient`: Bot-Spieler, Modi `idle` und `smoke`.
- `third_party/LiteNetLib` 1.2.0 als `XC.LiteNetLib` (net472 + netstandard2.0).
- `XC.Core` (BSIPA-Plugin): Modulsystem mit Auto-Discovery, An/Aus ab dem nächsten Szenenwechsel, Fehler-Isolation, XC-Menü-Button mit Modul-Liste, JSON-Config unter `UserData/XC/`.
- `XC.Sample`: Beispielmodul.
- `docs/game-hooks.md`: geprüfte Signaturen für 1.40.8.
- `XC.Multiplayer` (Spiel-Teil): Multiplayer-Seite im XC-Menü, Raum erstellen/per Code beitreten, Lobby (Spieler, Host, Ready, Map-Status), Song-Auswahl aus eigenen Levels (Besitz geprüft), Start/Force Start, synchroner Start (Song wird gehalten und zur Serverzeit freigegeben), Live-Scores, Ergebnisse, Score-Upload nach E4.
- Fehlende Custom-Maps werden automatisch von BeatSaver geladen; Beitritt per Raum-Code; Pause-Resync (E3); No-Fail-Raum-Modifier.
- `XC.TestHarness` + `tools/harness/xcharness.py`: automatische Spieltests im Sealskin-Container, Szenarien `module-toggle` und `mp-round`.
- Live-An/Aus von Modulen ohne Szenenwechsel (`XcModuleBehaviour`), Modul-Seiten im XC-Menü.
- Tests: 122 Protokoll-Tests, 44 Server-Tests (inkl. End-to-End über echtes UDP).
