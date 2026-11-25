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
- Dateibasiert statt Netzwerk: Der Spielordner ist ein Volume des Containers, es wird kein Port gebraucht.

## Befehle (Plugin)
| Aktion | Argumente | Ergebnis |
|---|---|---|
| `state` | – | `contexts`, aktive `flow`-Coordinators, sichtbare `buttons`, `toggles` (`label`, `on`), `texts`, `lastLevelResult` |
| `click` | `text`, optional `index` | klickt den sichtbaren Button mit genau diesem Text (Groß/klein egal) |
| `toggle` | `label`, `value` | setzt den sichtbaren Schalter, dessen Beschriftung mit `label` beginnt |
| `screenshot` | `file` | PNG unter `screenshots/` (Unity `ScreenCapture`) |
| `log` | `text` | schreibt `[MARK] text` ins Spiel-Log |
| `pause` | – | pausiert das laufende Level (`PauseController.Pause()`) |
| `start-level` | `levelId`, `characteristic` (Standard), `difficulty` (Normal), `startTimeSec`, `noFail` (true) | startet ein Solo-Level wie die Song-Auswahl (game-hooks H2); das Ergebnis landet in `state.lastLevelResult` |

## Szenarien
JSON-Dateien unter `tools/harness/scenarios/`. Schritte:
| Schritt | Bedeutung |
|---|---|
| `{"do": "<aktion>", …args}` | Befehl ausführen (`name` = Beschriftung im Bericht) |
| `{"expect": {…}, "timeout": s}` | `state` abfragen, bis alles passt: `context`, `buttons_contain`, `texts_contain`, `toggle {label,on}`, `level_result {…}` |
| `{"expect_log": "regex", "timeout": s}` | wartet auf eine Log-Zeile **nach** der letzten Markierung |
| `{"mark_log": true}` | setzt die Log-Markierung auf „jetzt" |
| `{"expect_no_errors": true}` | keine `ERROR`/`CRITICAL`-Zeilen seit der Markierung |
| `{"sleep": s}` / `{"restart": true}` | warten / Spiel neu starten |

## Benutzen
```bash
python3 tools/harness/xcharness.py run tools/harness/scenarios/module-toggle.json --restart
python3 tools/harness/xcharness.py cmd state
python3 tools/harness/xcharness.py cmd click text=XC
python3 tools/harness/xcharness.py restart
```
Voraussetzungen: Sealskin „Gaming Desktop" läuft, Steam ist darin angemeldet (der Runner startet Steam selbst, ein neuer QR-Login braucht aber einen Menschen). Spiel-Plugins werden per `dotnet build` direkt in den Spielordner des Containers gebaut (siehe AGENTS.md 4.2b).

## Szenarien-Übersicht
| Datei | Prüft | Letzter Lauf |
|---|---|---|
| `module-toggle.json` | XC-Menü, Live-An/Aus von XC.Sample, Solo-Level mit Modul aktiv, Verlassen per Pausenmenü, keine Fehler | ✅ 25.11.2026 |
