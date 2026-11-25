# Changelog

## [Unveröffentlicht] – 0.1.0
### Behoben
- `LocalClock` lief auf Linux nach ~107 Tagen Uptime über (negative Zeit): Bots schickten keine Live-Scores. Jetzt überlauffreie Umrechnung + Tests.

### Neu
- Lobby-Steuerung in der Mitte unter *Start* (statt Leiste am Boden + Einstellungs-Modal): Code standardmäßig verdeckt, Symbol-Knöpfe (Code zeigen, neuer Code, öffentlich/privat) mit Tooltips, Host-Einstellungen direkt einstellbar, Status in der Titelleiste.
- Host sieht in der Spielerliste seine eigene Auswahl.
- Server-Browser (Original-Bildschirm, öffentliche Räume, `GET /rooms`) und Quick Play (Original-Auswahl, serverseitige Räume ohne Host, Countdown, `POST /quickplay`). Pakete `RerollCode` 36, `RoomCodeChanged` 37, `RoomCountdown` 38; `RoomState` v3, `RoomSettings` v2.
- Start-Ablauf wie im Original: Maps laden (bis 40 s), 5 s Lobby-Countdown mit Original-Gong (Unready/Zurück gesperrt), im Level „READY! / SET! / GO!" bis zum synchronen Start (`StartLeadMs` 3500). `RoomCountdown` mit `StartStage`.
- Testumgebung: 1912×1068 Vollbild, FPFC-Sichtfeld 80°; Harness klickt Symbol-Knöpfe über den Tooltip (`hint:`).
- „Online“ im Hauptmenü öffnet XC Multiplayer (abschaltbar); XC-Einstellungen links neben der Moduswahl.
- Eigenes Pausenmenü im Multiplayer: der Song läuft weiter, kein Sync-Verlust.
- Lobby: Rangliste des Levels rechts umschaltbar; BetterSongSearch direkt aus der Lobby.
- Anordnung der Mitspieler im Level: *Lanes* (eigene Bahnen, rot bei Fehlern) oder *Gallery* (hinten links/rechts), auf einem gemeinsamen Ring, damit gegenseitige Blicke stimmen.
- Core-API: `IXcPages.OpenFromMainMenu<T>()`.
- Lobby nach MP+-Vorbild: Song-Karte über dem Titel (Werte der gewählten Schwierigkeit), Schwierigkeitsauswahl zwischen Modifiern und *Start*, Symbol-Knöpfe neben dem Titel, Ping je Spieler in der Spielerliste (Paket `PlayerPings` 39), kein doppelter Code, kein Ping/Clock unten.
- Raumeinstellungen als eigener Tab rechts (Zahnrad) statt unter *Start*; Schwierigkeitsauswahl mit Hintergrund, kompaktere Song-Karte, breitere Bahnen.
- Quick Play wählt per Abstimmung (meistgewünscht, bei Gleichstand der erste Vorschlag); Raum-Codes ohne anstößige Buchstabenfolgen (Ideen aus BeatUpRcelyte).
- Behoben: Spielerliste konnte beim Beitritt eine NullReferenceException werfen (leere Zellentexte).
- Raumoptionen: Song-Auswahl-Modi (Host, Abstimmung, reihum, zufälliger Spieler; Paket `PickerChanged` 40), eigene Schwierigkeit/Modifier pro Spieler (`SetPlayerOptions` 41/`PlayerOptions` 42), Schwierigkeit wechseln im Pausenmenü (Wiedereinstieg an der gemeinsamen Position), Countdown-Länge, Ergebnisse überspringen. `RoomSettings` v3, `RoomState` v4.
- Server: Wiederverbinden mit derselben User-ID ersetzt die alte Sitzung sofort (Fehler `Replaced`, Host-Rechte bleiben 60 s), Posen/Live-Scores werden bei gestauter Verbindung ausgelassen.
- Harness: Fehler anderer Mods lassen Szenarien nicht mehr scheitern; neue Befehle `set-setting`, `select-segment`; Namensprüfung umfasst `XC.Protocol` (Kollision `SongSelectionMode` → `SongPickMode`).
- XC Core: Einstellungen pro Modul (Zahnrad im XC-Menü, `AddSettingsView`) und Statuszeile (`IXcModuleStatus`); Multiplayer zeigt Verbindung, Raumart, Spieler und Ping.
- Download-Fortschritt pro Spieler in der Spielerliste (`MapProgress` 43/`PlayerMapProgress` 44).
- Map-Weitergabe für Maps, die nicht auf BeatSaver sind (`RequestMapShare` 45, `MapShareStatus` 46, `UploadMapShare` 47, `PUT/GET /maps/{hash}`), mit Prüfung von Größe, Dateitypen und Mod-Anforderungen.
- Zuschauen Stufe B: Notenereignisse (`NoteEvents` 71/`PlayerNoteEvents` 72), Zuschauer spielt die Map lokal und sieht die Treffer des Spielers; Bahnen leuchten pro Note (abschaltbar: *Others' notes*).
- Live-Rangliste als Counters+-Zähler „XC Live“ (optional, frei positionierbar).
- BetterSongSearch in der Lobby: „Play“ wird zu „Select“ und öffnet den XC-Song-Browser mit dem Song; Bahnen laufen parallel zur eigenen Plattform.
- Behoben: Verlassen eines Raums warf eine NullReferenceException (Disconnect-Ereignis während `Leave`).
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
