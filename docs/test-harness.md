# Test-Harness (automatische Spieltests)

> **Nur für die Entwicklung.** `XC.TestHarness.dll` niemals an Spieler ausliefern.

Damit lassen sich Spieltests ohne Menschen ausführen, z. B. durch Claude Code auf dem Homelab.

## Aufbau
```
tools/harness/xcharness.py  ──schreibt──►  <Spiel>/UserData/XC.TestHarness/commands/<id>.json
         ▲                                              │  (Plugin pollt alle 100 ms, Unity-Hauptthread)
         └──────────liest──────────  results/<id>.json ◄┘
                                     screenshots/*.png, Logs/_latest.log
```
- **Plugin** `tools/XC.TestHarness` (BSIPA, net472): führt Befehle aus und kennt die aktiven Zenject-Kontexte (`menu`, `gameplay`).
- **Runner** `tools/harness/xcharness.py` (Python, nur Standardbibliothek): startet bei Bedarf Steam und das Spiel im Sealskin-Container, arbeitet Szenarien ab und legt Berichte unter `/home/CodeProjects/test-runs/<zeit>-<name>/` ab (`report.json`, `game.log`, Screenshots).
- UI-Aktionen warten automatisch, bis keine Menü-Animation mehr läuft (Antwort `busy`, der Runner wiederholt). Ein Mensch kann während einer Animation nicht klicken, und HMUI ignoriert dann manche Aktionen.
- Bei jedem Neustart des Spiels (`--restart`, `restart`) löscht der Runner die gespeicherten Raum-Einstellungen (`RoomDefaults`, `RoomForbiddenMods` in `UserData/XC/XC.Multiplayer.json`), damit Szenarien nichts voneinander erben. Ohne `--restart` gelten die Werte des vorigen Szenarios weiter. Der Spielordner ist ein Volume des Containers, es wird kein Port gebraucht.

## Befehle (Plugin)
| Aktion | Argumente | Ergebnis |
|---|---|---|
| `state` | – | `contexts`, aktive `flow`-Coordinators, sichtbare `buttons`, `toggles` (`label`, `on`), `texts`, `lastLevelResult` |
| `click` | `text`, optional `index` | klickt den sichtbaren Button mit genau diesem Text (Groß/klein egal). Symbol-Knöpfe ohne Text heißen `hint:<Tooltip>`; `text` `hint:Anfang` trifft den Tooltip-Anfang |
| `toggle` | `label`, `value` | setzt den sichtbaren Schalter, dessen Beschriftung mit `label` beginnt |
| `screenshot` | `file`, optional `yaw`/`pitch` (Grad) | PNG unter `screenshots/` (Unity `ScreenCapture`); mit `yaw`/`pitch` wird die Kamera für ein Bild gedreht (Seitenblick auf Avatare und Bahnen) |
| `log` | `text` | schreibt `[MARK] text` ins Spiel-Log |
| `pause` | – | pausiert das laufende Level (`PauseController.Pause()`) |
| `set-string` | `label`, `value` | füllt ein BSML-Textfeld wie über die Tastatur |
| `select-cell` | `text` | wählt die Listenzeile, deren Text `text` enthält (scrollt in BSML-Listen dorthin) |
| `set-input` | `value` | schreibt in das sichtbare Spiel-Eingabefeld (z. B. Original-Code-Eingabe) und löst die Änderung aus |
| `select-level` | `levelId` | wählt ein Level im sichtbaren Original-Song-Browser |
| `click-cell-button` | `text`, `field` | klickt in der sichtbaren Tabellenzeile mit `text` den Knopf im privaten Feld `field` (z. B. `_useBeatmapButton` der Original-Spielerliste) |
| `avatar-look` | – | eigenes Avatar-Aussehen des Spiels als `hash:hex;…` (asynchron: erst `ready=false`, dann der Wert) |
| `set-setting` | `label`, `value` | setzt eine BSML-Listen- oder Zahlen-Einstellung über ihre Beschriftung (`"Round robin"`, `"2"`) |
| `select-segment` | `text` | wählt das Segment mit diesem Text (z. B. Schwierigkeits-Tabs) wie ein Klick: über die Zelle selbst, damit auch Zellen reagieren, die Mods anhängen (BSS) |
| `back` | – | drückt den Zurück-Knopf (Handler des aktiven FlowCoordinators) |
| `start-level` | `levelId`, `characteristic` (Standard), `difficulty` (Normal), `startTimeSec`, `noFail` (true) | startet ein Solo-Level wie die Song-Auswahl (game-hooks H2); das Ergebnis landet in `state.lastLevelResult` |

## Szenarien
JSON-Dateien unter `tools/harness/scenarios/`. Schritte:
| Schritt | Bedeutung |
|---|---|
| `{"do": "<aktion>", …args}` | Befehl ausführen (`name` = Beschriftung im Bericht) |
| `{"expect": {…}, "timeout": s}` | `state` abfragen, bis alles passt: `context`, `buttons_contain`, `texts_contain`, `texts_match` (Regex), `texts_not_contain`, `flow_contains` (aktiver FlowCoordinator), `top_contains` (oberste Ansicht eines Flows), `toggle {label,on}`, `level_result {…}` |
| `{"expect_log": "regex", "timeout": s}` | wartet auf eine Log-Zeile **nach** der letzten Markierung |
| `{"mark_log": true}` | setzt die Log-Markierung auf „jetzt" |
| `{"expect_no_errors": true}` | keine `ERROR`/`CRITICAL`-Einträge seit der Markierung, die XC betreffen (XC-Logquelle oder XC im Stacktrace); Fehler anderer Mods zählen nicht |
| `{"capture": {"regex": "…(x)…", "var": "name"}}` | wartet auf einen sichtbaren Text (mit `"source": "log"`: auf eine Zeile im Spiel-Log, letzte gewinnt) und speichert Gruppe 1 als `${name}` |
| `{"spawn_bots": {"room": "${code}", "count": 2, "song_sec": 60}}` | startet `XC.FakeClient`-Bots gegen den Dev-Server (`xc-server-dev`), Log `bots-<name>.log` |
| `{"expect_bot_log": "regex"}` | wartet auf eine Zeile im Bot-Log |
| `{"capture_bot_log": {"bots": "Host", "regex": "…(x)…", "var": "code"}}` | liest einen Wert aus dem Bot-Log (z. B. den Raum-Code, wenn ein Bot Host ist) |
| `{"make_shared_test_map": {"key": "43a1f", "var": "hash", "zip_var": "zip"}}` | baut aus einer BeatSaver-Map eine mit neuem Hash (nicht auf BeatSaver) als Zip und entfernt ältere geteilte Kopien im Spiel; Mod-Anforderungen werden auf die erlaubten gekürzt (`"requirements": [...]` setzt sie explizit), jeder Lauf bekommt einen neuen Hash |
| `{"download_map": {"key": "43a1f", "var": "mapzip"}}` | lädt ein BeatSaver-Zip für Bots (`--note-map`) |
| `{"delete_custom_level": "43a1f"}` | löscht `CustomLevels/<key> (…)` im Testspiel (nur BeatSaver-Keys) |
| `{"sleep": s}` / `{"restart": true}` | warten / Spiel neu starten |
| `"optional": true` (an jedem Schritt) | Fehler wird als `SKIP` gemeldet statt abzubrechen (z. B. *Download*, wenn der Song schon da ist) |

## Benutzen
```bash
python3 tools/harness/xcharness.py run tools/harness/scenarios/*.json --restart   # komplette Regression (~5 min)
python3 tools/harness/xcharness.py run tools/harness/scenarios/module-toggle.json --restart
python3 tools/harness/xcharness.py cmd state
python3 tools/harness/xcharness.py cmd click text=XC
python3 tools/harness/xcharness.py restart
```
Voraussetzungen: Sealskin „Gaming Desktop" läuft, Steam ist darin angemeldet (der Runner startet Steam selbst, ein neuer QR-Login braucht aber einen Menschen). Spiel-Plugins werden per `dotnet build` direkt in den Spielordner des Containers gebaut (siehe AGENTS.md 4.2b).

### Windows-PC
```powershell
$env:XC_GAME_DIR = 'F:\BSManager\BSInstances\1.40.8'   # Spielordner
dotnet build tools\XC.TestHarness -c Debug                # braucht tools\XC.TestHarness\XC.TestHarness.csproj.user
dotnet run --project src\XC.Server                         # zweites Fenster: lokaler Server für die Bots
python tools\harness\xcharness.py run tools\harness\scenarios\mp-lobby-ui.json --restart
```
- Der Runner startet `Beat Saber.exe fpfc` direkt im Spielordner (mit `SteamAppId=620980`, sonst startet Steam seine eigene Installation); Steam muss laufen. Bots sprechen mit `http://127.0.0.1:5180` (`XC_DEV_SERVER_URL` ändert das). Berichte landen unter `test-runs/` im Repo (ignoriert).
- Das Spielfenster ist dabei auf dem Bildschirm sichtbar. Gedrehte Screenshots (`yaw`/`pitch`) rendern die Hauptkamera direkt, weil Desktop-Kamera-Mods wie Camera2 im Fenster ihre eigenen Kameras zeigen.
- Danach `Plugins\XC.TestHarness.dll` wieder löschen (nur für Tests, öffnet eine Steuer-Schnittstelle).

## Szenarien-Übersicht
| Datei | Prüft | Letzter Lauf |
|---|---|---|
| `mp-rules.json` | #5: Bots melden IntroSkip, Host verbietet es → Bots markiert + nicht ready, Server verweigert Ready; Regel aufheben → Bots wieder ready | ✅ 25.11.2026 |
| `mp-round.json` | Multiplayer-MVP: Raum erstellen, 2 Bots treten bei, Song wählen, alle bereit, Lobby-Countdown (Zurück gesperrt), READY/SET/GO im Level, synchroner Start (Song gehalten → freigegeben), Level verlassen, Ergebnisse, keine Fehler | ✅ 25.11.2026 |
| `mp-jump-in.json` | #4 + #6: zwei Bots spielen schon, das Spiel tritt per Code bei, hört die Lobby-Musik an der Rundenposition und steigt mitten im Song ein (Practice-Start, Freigabe an der gemeinsamen Position) | ✅ 25.11.2026 |
| `mp-avatars.json` | Phase 5: Bots senden Posen und das echte Avatar-Aussehen des Spiels; Original-Avatare erscheinen in Lobby und Level | ✅ 25.11.2026 |
| `mp-spectate.json` | #3 Stufe A: Bots spielen, das Spiel tritt bei, schaut zu (Avatar vorne-links, keine Noten), schaltet mit *Next* auf den zweiten Spieler | ✅ 25.11.2026 |
| `mp-introskip.json` | #5 Soft-Disable: Spiel mit installiertem IntroSkip, Host verbietet es → XC neutralisiert IntroSkip, Spieler nicht blockiert, IntroSkip im Level übersprungen | ✅ 25.11.2026 |
| `mp-suggest.json` | Bot schlägt Song + No Fail vor, Host übernimmt beides über die Original-Spielerliste | ✅ 25.11.2026 |
| `mp-join-download.json` | Phase 3: Bot ist Host mit echter BeatSaver-Map, Spiel tritt per Code bei, lädt die Map automatisch, spielt die Runde | ✅ 25.11.2026 |
| `mp-lobby-ui.json` | Titel-Knöpfe: Code verdeckt, zeigen, neuer Code, öffentlich; Bot tritt bei, Spiel verlässt den Raum und tritt über den Original-Server-Browser wieder bei | ✅ 25.11.2026 |
| `mp-sync.json` | Sync mit anderen: Bots hosten Gloom (d7fa, Hard) und schlagen ihre Noten wirklich (Schwünge zur Notenzeit, Notenereignisse); das Spiel spielt mit, Drift wird gemessen, Bahnen mit Noten-Modellen, Seitenblick-Screenshots, Original-Pausenmenü ohne Restart bei laufendem Song | – |
| `mp-quickplay-pool.json` | Quick Play ohne Vorschlag: Server wählt einen Song aus seinem Pool, das Spiel lädt ihn von BeatSaver, Runde startet | ✅ 25.11.2026 |
| `mp-quickplay.json` | Quick Play: Original-Auswahl (All), Bot tritt demselben Quick-Play-Raum bei und schlägt einen Song vor, alle bereit → Server wählt, wartet auf Maps, Countdown mit Gong, READY/SET/GO, synchroner Start | ✅ 25.11.2026 |
| `mp-online-button.json` | Knopf „Online“ im Hauptmenü öffnet XC Multiplayer (XC-Einstellungen links), Zurück führt ins Hauptmenü | ✅ 25.11.2026 |
| `mp-room-options.json` | Raumoptionen: reihum wählen, eigene Schwierigkeit (Bots Hard, Spiel wechselt im Pausenmenü auf Expert und steigt wieder ein), 2-s-Countdown, Ergebnisse überspringen, danach ist Bot1 dran | ✅ 25.11.2026 |
| `mp-map-share.json` | Map-Weitergabe: Bot-Host spielt eine Map, die es auf BeatSaver nicht gibt; Spiel fragt, Bot lädt hoch, Spiel lädt sie vom Server, prüft und spielt | – |
| `mp-spectate-replay.json` | Zuschauen Stufe B: Bots senden echte Notenereignisse der Map 43a1f, das Spiel schaut zu und spielt die Treffer nach | – |
| `mp-pause.json` | Pause in der Runde: XC-Pausenmenü, der Song läuft weiter; *Continue* schließt es, *Menu* verlässt das Level | ✅ 25.11.2026 |
| `module-toggle.json` | XC-Menü, Live-An/Aus von XC.Sample, Solo-Level mit Modul aktiv, Verlassen per Pausenmenü, keine Fehler | ✅ 25.11.2026 |
