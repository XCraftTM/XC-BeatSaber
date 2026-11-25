# Weiterentwickeln auf dem Windows-PC

Anleitung für Erik und für die lokale Claude-Code-Sitzung auf dem Windows-PC.
Stand: 25.11.2026, Commit `e8dc02d` (alle 18 Harness-Szenarien grün auf dem Homelab).

---

## 1. Zum Einfügen in den lokalen Chat

Den folgenden Block als erste Nachricht in Claude Code (im Ordner `XC-BeatSaber`) einfügen:

```text
Wir entwickeln XC weiter (Beat-Saber-Mod-Framework + eigener Multiplayer-Server).
Lies zuerst AGENTS.md, PLAN.md und docs/windows-dev.md – dort steht alles.

Arbeitsweise:
- Arbeite selbstständig weiter und entscheide technische Fragen selbst (dokumentieren in docs/ und
  CHANGELOG.md). Frag nur bei Dingen, die nach außen wirken oder riskant sind (öffentliche Ports,
  Deployment auf den Rootserver, Löschen von Nutzerdaten, Pushen in fremde Repos).
- Doku auf Deutsch, Code/Kommentare/Commits auf Englisch. Doku im selben Commit wie der Code.
- Vor jedem Commit: tools/scripts/check_name_clashes.py, dotnet test XC.NoGame.slnf.
- Bauen auf dem PC: dotnet build XC.NoHarness.slnf -c Debug (Spiel vorher schließen).
- Git: vor der Arbeit `git pull`, nach jedem Commit `git push` (Remote = Homelab, per SSH).
- Ich teste in VR auf diesem PC; sag mir genau, was ich im Spiel prüfen soll.

Richte als Erstes die Entwicklungsumgebung nach docs/windows-dev.md Abschnitt 2 ein
(prüfe, was schon da ist, lege die *.csproj.user-Dateien mit meinem Beat-Saber-Pfad an, baue
die Lösung, starte den Server) und sag mir dann, was ich im Spiel testen soll (Abschnitt 4).
Mein Beat-Saber-1.40.8-Ordner ist: <HIER DEN PFAD EINTRAGEN, z. B. D:\BSManager\BSInstances\1.40.8>
```

---

## 2. Einrichtung (einmalig)

### 2.1 Werkzeuge
- **Git** und **.NET 10 SDK** (`dotnet --version` ≥ 10.0). Visual Studio 2022 / Rider sind optional.
- Die Spiel-Plugins zielen auf .NET Framework 4.7.2; die Referenz-Assemblies kommen per NuGet,
  ein Developer Pack ist nicht nötig.

### 2.2 Beat Saber 1.40.8 mit Mods
- Spiel über **BSManager** (Version 1.40.8).
- **Pflicht** (BeatMods, Versionen aus `docs/version-matrix.md`): BSIPA 4.3.6, SiraUtil 3.2.1,
  BSML 1.12.5, SongCore 3.15.3 (+ System.IO.Compression). BSManager kann sie installieren.
- **Optional, aber getestet** (Zips liegen auf dem Homelab, siehe unten): BetterSongSearch,
  Counters+, Chroma/Noodle/MappingExtensions (+ Heck, CustomJSONData, LookupID), BeatLeader,
  ScoreSaber, IntroSkip, BeatSaberPlus u. a.
- Zips vom Homelab holen (PowerShell):
  ```powershell
  scp -r xcrafttm@192.168.178.100:/home/CodeProjects/tools/beatmods .\mods-pflicht
  scp -r xcrafttm@192.168.178.100:/home/CodeProjects/tools/compat/zips .\mods-optional
  ```
  Installieren: Zip-Inhalt in den Spielordner entpacken (Ordnerstruktur `Plugins\`, `Libs\` bleibt).
  BSIPA danach einmal ausführen (`IPA.exe` im Spielordner), falls BSManager das nicht macht.

### 2.3 Pfad zum Spiel (`*.csproj.user`, nicht im Git)
In diese Ordner je eine Datei mit dem Namen `<Projekt>.csproj.user`:
`src\XC.Core\XC.Core.csproj.user`, `src\XC.Multiplayer\XC.Multiplayer.csproj.user`,
`src\XC.Sample\XC.Sample.csproj.user`, optional `tools\XC.TestHarness\XC.TestHarness.csproj.user`.

```xml
<Project>
  <PropertyGroup>
    <BeatSaberDir>D:\BSManager\BSInstances\1.40.8</BeatSaberDir>
  </PropertyGroup>
</Project>
```

`XC.TestHarness` ist nur für die automatischen Tests (öffnet eine lokale Steuer-Schnittstelle).
Seine `.csproj.user` darf es geben (für Tests auf dem PC, siehe Abschnitt 3), aber für normales
Spielen `Plugins\XC.TestHarness.dll` löschen. `XC.NoHarness.slnf` baut es nicht mit.

### 2.4 Bauen
```powershell
dotnet build XC.NoHarness.slnf -c Debug   # alles außer TestHarness; kopiert XC.Core/XC.Multiplayer/XC.Sample nach Plugins\
dotnet test XC.NoGame.slnf                # Protokoll- und Server-Tests (ohne Spiel), 221 + 97 Tests
```
Das Spiel muss beim Bauen geschlossen sein (sonst sind die DLLs gesperrt).
`dotnet build XC.sln` braucht zusätzlich `XC.TestHarness.csproj.user` und bricht sonst ab; auf dem
Spiel-PC deshalb immer `XC.NoHarness.slnf` verwenden.

### 2.4a Andere Multiplayer-Mods
XC ersetzt den Knopf *Online* und nutzt die Original-Multiplayer-Bildschirme. **Nicht getestet**
ist das Zusammenspiel mit MultiplayerCore, BeatTogether, MultiplayerExtensions, MultiplayerInfo,
MultiplayerMirror und BeatSaberPlus_Multiplayer: Sie patchen dieselben Bildschirme. Für den ersten
VR-Test diese DLLs aus `Plugins\` in einen Ordner außerhalb des Spiels verschieben; danach
gezielt einzeln wieder hinzunehmen, um Konflikte zu finden.

### 2.5 Server lokal
```powershell
dotnet run --project src\XC.Server
```
- REST auf `http://127.0.0.1:5180`, UDP 7650. Windows-Firewall: „Private Netzwerke" erlauben.
- Im Spiel ist `ServerUrl` standardmäßig `http://127.0.0.1:5180`
  (`UserData\XC\XC.Multiplayer.json`, auch im XC-Menü → Multiplayer → Zahnrad → *Server*).
- Mitspieler simulieren:
  ```powershell
  # Bots treten deinem Raum bei (Code aus der Lobby, Code-Anzeige über das Augen-Symbol)
  dotnet run --project tools\XC.FakeClient -- --room ABCDE --bots 2
  # Bots hosten selbst und spielen eine echte Map (schlagen die Noten im Takt)
  dotnet run --project tools\XC.FakeClient -- --bots 2 --level custom_level_823B4E880BAAC024728AE96A7C20E28026C4585D --song-name Gloom --note-map .\d7fa.zip --note-difficulty Hard --min-players 3
  ```
  `d7fa.zip` = BeatSaver-Download von Gloom (https://beatsaver.com/maps/d7fa). Der Raumcode steht in
  der Ausgabe („Created room …“). Alle Optionen: `dotnet run --project tools\XC.FakeClient -- --help`.

---

## 3. Zusammenarbeit Homelab ↔ PC
- Remote `origin` = `ssh://xcrafttm@192.168.178.100/home/CodeProjects/git/XC-BeatSaber.git`
  (Bare-Repo auf dem Homelab). Die Homelab-Sitzung arbeitet im selben Repo.
- Vor der Arbeit `git pull`, nach jedem Commit `git push`. Bei Konflikten: rebase, nicht mergen
  (`git pull --rebase`).
- Ohne SSH-Schlüssel fragt Git jedes Mal nach dem Passwort. Einmalig einrichten:
  `ssh-keygen -t ed25519`, dann den Inhalt von `~\.ssh\id_ed25519.pub` auf dem Homelab an
  `/home/xcrafttm/.ssh/authorized_keys` anhängen.
- **Automatische Spieltests** (`tools/harness/xcharness.py`) laufen auf dem Homelab (Sealskin-Container)
  und seit 25.11.2026 auch auf dem PC im Desktop-Modus (`$env:XC_GAME_DIR` setzen, Server lokal starten,
  siehe `docs/test-harness.md`, Abschnitt „Windows-PC“). Das Spielfenster öffnet sich dabei. Gefühl und
  Timing in VR testet Erik von Hand.
- Die Namensprüfung (`tools/scripts/check_name_clashes.py`) braucht das Dekompilat und läuft nur auf dem
  Homelab. Auf dem PC lassen sich neue Typnamen mit `ilspycmd -l cisde <dll>` gegen die Spiel-DLLs
  prüfen (`ilspycmd` ist installiert).
- Server-/Protokoll-Tests (`dotnet test XC.NoGame.slnf`) laufen überall.

---

## 4. Was in VR zu testen ist (noch nie in VR geprüft)

Ablauf: Server starten, Spiel starten, Hauptmenü → **Online** (öffnet XC Multiplayer).

| # | Prüfen | Erwartung |
|---|---|---|
| 1 | Online-Button, Modus-Auswahl, *Create Server* | Original-Multiplayer-Bildschirme, links die XC-Einstellungen |
| 2 | Lobby: links Tab **Multiplayer** (vorausgewählt: Code-Knopf `*****`, Raum-Einstellungen), drei Knöpfe rechts neben dem Titel (Schloss, Kreispfeil, Auge), Modifier schon vor dem Song, Song-Karte über dem Titel | alles mit dem Laserpointer klickbar, Beschriftungen nicht abgeschnitten, Karte zeigt echte Noten-/Wandzahlen |
| 3 | Bots beitreten lassen (2.5) | Spielerliste mit Ping, Avatare im Ring um dich (echte Spiel-Avatare) |
| 4 | *Start*: Gong, 5-s-Countdown, Level lädt, READY/SET/GO | synchroner Start, Gong nur in der Lobby |
| 5 | Im Level (Layout *Lanes*) | Mitspieler links/rechts mit **echten Säbeln + Leuchtspur**, auf ihren Bahnen fliegen ihre Noten (echte Modelle), Fehler rot; mit `--note-map` schlagen die Bots im Takt |
| 6 | Pause (Menütaste) | **Original-Pausenmenü**, Song läuft weiter, kein *Restart*; *Continue* → weiter im Takt |
| 7 | Live-Rangliste (Counters+ „XC Live“ oder schwebendes Panel) | Werte laufen mit |
| 8 | Ergebnis-Bildschirm, zurück in die Lobby | Original-Ergebnisse, Song-Auswahl wieder möglich |
| 9 | Zuschauen: Runde ohne dich laufen lassen, *Watch* | Level läuft ~0,75 s versetzt, beobachteter Spieler vorne links, seine Treffer lassen Noten verschwinden |
| 10 | Quick Play (*Join* ohne Vorschlag, mit Bot `--quickplay 31`) | Server wählt einen Song aus seinem Pool |
| 11 | Gefühl für Sync | Bots/Bahnen wirken im Takt; Log `Sync: song … ms` (in `Logs\_latest.log`) bleibt bei ±30 ms |

Auffälligkeiten mit Screenshot/Log (`Logs\_latest.log`) an Claude geben; Log-Zeilen von XC
beginnen mit `XC Multiplayer/` bzw. `XC Core/`.

---

## 5. Was sonst offen ist
- **Rootserver-Umzug** (`docs/server-operations.md`, Checkliste dort): erst nach dem VR-Test und
  nur mit Eriks Freigabe; braucht SSH-Zugang zum Rootserver, Proxy-Host mit
  `client_max_body_size 60m;`, UDP 7650 offen.
- Ideen für später: `PLAN.md`, Abschnitt „Später“.
