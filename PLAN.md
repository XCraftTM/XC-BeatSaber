# XC für Beat Saber – Projektplan (v2)

> **Projekt:** Modulares Mod-Framework **XC Core** + erstes Modul **XC Multiplayer** mit **eigener Server-Infrastruktur**
> **Zielversion:** Beat Saber **1.40.8** (PC, BSIPA). Später evtl. 1.44.1 (nicht Teil dieses Plans)
> **Stand:** 25.11.2026 – v0.1.0: Protokoll, Server, FakeClient und spielunabhängiger Netzwerk-Client fertig und getestet. Spiel-Plugins warten auf die Spiel-DLLs (siehe §6.1)
> **Begleitdatei:** [`AGENTS.md`](./AGENTS.md) – verbindliche Regeln für Code, Kommentare und Updates (Menschen *und* KIs)

---

## 0. Kurzfassung

**Was sich gegenüber v1 geändert hat:** Es wird **nicht** auf dem Vanilla-Multiplayer, MultiplayerCore oder BeatTogether aufgebaut. Stattdessen:

1. **XC Core**: ein eigenes Framework im Spiel (eigener Menü-Button, Modul-Liste mit An/Aus-Schaltern, Einstellungen, Theme, Logging, Config, Netzwerk-Basis). Jedes Modul ist eine eigene DLL.
2. **XC Multiplayer**: das erste Modul. Eigene Lobby, eigenes Netzwerkprotokoll, eigener Server.
3. **XC Server**: eigener Server (.NET 10, Docker) auf deinem Rootserver.

**Kernidee XC Multiplayer:** *Jeder spielt das Level lokal als normales Solo-Level, der Server synchronisiert.* Der Server bestimmt eine gemeinsame Startzeit, alle starten exakt dann. Während des Spiels fließen Scores, Posen (Kopf/Hände) und Noten-Ereignisse über den Server. Damit fällt das schwer moddbare Vanilla-MP komplett weg. Außerdem werden einige deiner Wunsch-Features **einfacher als in v1**: Einsteigen mitten im Song ist dann einfach „Level ab Sekunde X starten", und Zuschauen ist eine „Live-Wiederholung".

**Deine Einschätzung zur Wartung bestätigen die Daten teilweise:** Der BeatTogether-Client wurde zuletzt im Oktober 2024 aktualisiert (für 1.37.5). MultiplayerCore hat seit Dezember 2025 nur einen Branch „Initial working update for 1.42.0". Der BeatTogether-Server war bis April 2026 aktiv. Gerade die Client-Seite hängt also stark an Vanilla-Interna und hinkt hinterher.

---

## 1. Entscheidungen

### Getroffen (von dir)
- ✅ Eigene Infrastruktur (Client-Netzwerk + Server), kein Vanilla-MP / MultiplayerCore / BeatTogether
- ✅ Modularer Aufbau mit XC-Branding; Module sind im Spiel an- und abschaltbar
- ✅ Gut lesbarer, kommentierter, update-freundlicher Code + Doku für Menschen und KIs

### Offen (jeweils mit Empfehlung; ohne Rückmeldung gilt die Empfehlung)

| # | Frage | Empfehlung |
|---|---|---|
| E1 | **Namen/IDs** | Framework `XC Core` (Plugin-ID `XC.Core`), Module `XC.<Name>` (z. B. `XC.Multiplayer`), Repo `XC-BeatSaber` |
| E2 | **Ein Modul = eigene DLL?** | ✅ Ja. `XC.Core.dll` + `XC.Multiplayer.dll`. Freunde können Module weglassen, Module lassen sich einzeln updaten, und Fehler bleiben getrennt |
| E3 | **Pause im Multiplayer** | Pause erlaubt. Danach springt man auf die synchrone Song-Position zurück (gleiche Technik wie #6 Einsteigen) |
| E4 | **Ranglisten (BeatLeader/ScoreSaber)** | Weil Level als normale Solo-Level laufen, würden diese Mods Scores hochladen. Empfehlung: normales MP-Spiel → Upload **nur wenn Host es erlaubt**; Einsteigen/Pausen-Sprung (Practice) → **immer aus** |
| E5 | **Server-Adresse** | Subdomain auf deinem Rootserver (z. B. `xc.<deine-domain>`): HTTPS für die API über deinen Reverse-Proxy, UDP-Port direkt freigegeben |
| E6 | **Sprache** | Code + Kommentare Englisch, Doku Deutsch (wie v1) |
| E7 | **Anmeldung** | MVP: Plattform-User-ID + Name, Zugang per Raum-Code (für Freunde ausreichend). Später: Steam-Ticket-Prüfung am Server |

---

## 2. Recherche-Ergebnisse (relevant für v2)

### 2.1 Was wir übernehmen bzw. lernen
| Quelle | Erkenntnis |
|---|---|
| **ChatPlexSDK_BS** (MIT) | Gutes Vorbild für ein Modulsystem: Mods melden „Module" an, das SDK zeigt Einstellungen und An/Aus-Schalter. Außerdem gibt es versionsspezifische Helfer zum Starten von Leveln (`CP_SDK_BS.Game.LevelSelection/Levels`) und Level-Events über Patches auf `…ScenesTransitionSetupDataSO.Init`. **Nur als Inspiration**, keine Abhängigkeit |
| **BeatTogether-Server** (MIT) | Bewährte Timing-Werte als Startpunkt: Song-Start = Serverzeit + 500 ms + Puffer, Ladezeit-Limits je 15 s, Ergebnis-Wartezeit 20 s (für uns zu lang → #2) |
| **Vanilla-Protokoll** | Hat sich zwischen 1.40.8 und 1.42.0 geändert. Genau dieses Risiko entfällt mit eigenem Protokoll |
| **IntroSkip** | Lädt sich nur in Solo-/Kampagnen-Leveln. Da wir Solo-Level nutzen, wäre es **aktiv** → Lobby-Regeln (#5) werden Pflicht |
| **BeatLeader-Replays** (Format BSOR, offen) | Inspiration für „Zuschauen = Live-Replay" (Posen + Noten-Ereignisse) |

### 2.2 Technische Fakten zum Spiel
- Mods: `net472`, Unity. Die Netzwerk-Bibliothek **LiteNetLib liegt bereits im Spiel** (`Beat Saber_Data\Managed\LiteNetLib.dll`). Wenn wir eine eigene Kopie mit gleichem Namen mitliefern, gibt es Konflikte. Wenn wir die des Spiels nutzen, hängen wir an deren Version. **Lösung:** LiteNetLib (MIT) aus dem Quellcode unter eigenem Assembly-Namen bauen (`XC.LiteNetLib`) → unabhängig von Spiel-Updates.
- Modding-Stack 1.40.8 (BeatMods): BSIPA 4.3.6, SiraUtil 3.2.1, BSML 1.12.5, SongCore 3.15.3, BeatSaverSharp 3.4.5.
- Multiplayer+ (BS+) ist Closed Source und nutzt eigene Server → kein Code übernehmbar.

### 2.3 Warum der eigene Weg besser wartbar ist
Vanilla-MP ist mit vielen Spiel-Klassen verwoben (Lobby-Controller, Spieler-Fassaden, Zuschauer-Spots, Paket-Serializer). XC Multiplayer braucht nur wenige, relativ stabile Berührungspunkte:

| Berührungspunkt | Wofür |
|---|---|
| Menü-Button (BSML-API) | XC-Menü öffnen |
| Level starten (Solo, mit Practice-Startzeit) | Gemeinsamer Start, Einsteigen, Pausen-Sprung |
| Level-Daten (BeatmapLevel/BeatmapKey, SongCore) | Map-Auswahl, Hash, Download |
| Song-Zeit (`AudioTimeSyncController`) | Synchronisation |
| Score/Noten-Ereignisse (Score-Controller, BeatmapObjectManager) | Live-Scores, Zuschauen |
| Controller-/Kopf-Posen | Avatare, Zuschauen |
| Spieler-Daten/Einstellungen | Name, Höhe, Linkshänder, Farben |

Diese Punkte liegen gebündelt in **Spiel-Adaptern pro Version** (siehe 3.6). Beim Port auf 1.44.1 wird nur dort angepasst.

---

## 3. Architektur

### 3.1 Gesamtbild

```
┌──────────────────────── Beat Saber (PC) ────────────────────────┐
│  XC.Multiplayer.dll   (Modul)      XC.<Zukunft>.dll (Modul)    │
│        │ nutzt nur öffentliche XC-Core-API                     │
│  XC.Core.dll  ─ Modulsystem · Menü/UI/Theme · Config · Logging │
│               ─ Netzwerk-Client (XC.LiteNetLib) · Zeit-Sync    │
│               ─ Spiel-Adapter (V1_40_8)                        │
│  BSIPA · SiraUtil · BSML · SongCore                            │
└───────────────┬──────────────────────────────┬─────────────────┘
                │ HTTPS (REST)                 │ UDP (LiteNetLib)
                │ Räume, Status, Version       │ Echtzeit: Lobby, Sync, Posen, Scores
┌───────────────▼──────────────────────────────▼─────────────────┐
│ XC.Server (.NET 10, Docker, Rootserver)                         │
│  API · Raum-Verwaltung · Session/Relay · Zeitgeber · Regeln     │
└─────────────────────────────────────────────────────────────────┘
        XC.Protocol (netstandard2.0) ← von Client UND Server genutzt
```

### 3.2 XC Core (Framework)
- **Modulsystem:** Jedes Modul ist ein eigenes BSIPA-Plugin, das sich bei XC Core registriert (`IXcModule`: Id, Name, Beschreibung, Version, Icon, Einstellungs-View, `Enable()`/`Disable()`).
- **An/Aus im Spiel:** XC-Menü → Modul-Liste mit Schaltern. Module binden ihre Installer/Patches über XC Core. **Eine Änderung wirkt ab dem nächsten Szenenwechsel bzw. Menü-Neuaufbau.** Das ist bewusst so gewählt, weil es robuster ist als ein Hot-Unload mitten im Spiel. Abgeschaltete Module patchen nichts.
- **Isolation:** Wirft ein Modul beim Start einen Fehler, wird nur dieses Modul deaktiviert und im XC-Menü als „Fehler" markiert.
- **Gemeinsame Dienste:** Config (JSON pro Modul unter `UserData/XC/`), Logging (Präfix pro Modul), UI-Bausteine im **XC-Theme (Aqua)**, Netzwerk-Client, Zeit-Sync, Spiel-Adapter, Versions-/Update-Check (später evtl. über XC Conduit).

### 3.3 XC Multiplayer – Ablauf

```
Menü ─► XC ─► Multiplayer ─► Raum erstellen / Code eingeben
   Lobby: Spielerliste · Map-Auswahl (Host) · Modifier · Regeln · Bereit
   Host: Start/Force Start ─► Server: alle Maps vorhanden? ─► Startzeit T (Serverzeit)
   Alle Clients: Level als Solo-Level laden, bei T synchron starten
   Während des Spiels: Scores (≈2–5 Hz), Posen (≈30 Hz), Noten-Ereignisse ─► Server ─► andere
   Ende: Ergebnisse ─► Server ─► Ergebnis-Screen ─► (konfigurierbar kurz) ─► Lobby
```

Kernbausteine:
- **Zeit-Sync:** NTP-ähnlich (Ping/Pong, Median über mehrere Messungen) → jeder Client kennt `Serverzeit = lokale Zeit + Offset`. Das ist die Grundlage für alles Synchrone.
- **Song-Verteilung:** Map-Hash → fehlt lokal → Download über die BeatSaver-API → SongCore lädt neu. OST/DLC: Besitz prüfen, sonst kein Start für diesen Spieler.
- **Spieler-Einstellungen synchronisieren:** Modifier aus der Lobby werden beim Start erzwungen. Persönliche Einstellungen (NJS-Offset, Linkshänder, Höhe) werden mitgeschickt, weil Zuschauer sie brauchen.
- **Ergebnisse:** eigener XC-Ergebnis-Screen (Rangfolge, Accuracy, Misses).
- **Avatare:** MVP = einfache Köpfe/Säbel aus den Posen-Daten. Später optional Custom-Avatars-Integration.

### 3.4 XC Server
- **.NET 10**, ein Prozess, Docker-Image; ASP.NET Core Minimal API (HTTPS über deinen Reverse-Proxy) + LiteNetLib-UDP-Port.
- **Server-autoritativ** für: Raum-Status, Host-Rechte, Ready/Start, Startzeit, Regeln, Ergebnis-Wartezeit. Clients senden Wünsche, der Server entscheidet.
- **Relay** für Echtzeitdaten (Posen, Scores, Noten-Ereignisse). Zustand im Speicher, keine Datenbank im MVP.
- Endpunkte (MVP): `GET /status` (Version, Protokoll), `POST /rooms`, `GET /rooms/{code}`; der Rest läuft über UDP.

### 3.5 Protokoll (XC.Protocol)
- **Eine gemeinsame Bibliothek** für Client und Server (netstandard2.0) → keine Abweichungen zwischen Client und Server möglich.
- Handshake: Protokollversion + Mod-Version + Modul-Fähigkeiten. Bei inkompatiblen Versionen kommt eine klare Meldung im Spiel statt eines stillen Fehlers.
- Pakete versioniert (`byte Version`); neue Felder nur anhängen. Kanäle: *reliable ordered* (Lobby, Start, Ergebnisse), *unreliable sequenced* (Posen), *reliable* (Noten-Ereignisse).
- Jedes Paket in `docs/protocol.md` dokumentiert und per Test abgesichert (Roundtrip, Größe).

### 3.6 Versions-Adapter (für spätere Updates)
- Pro Projekt: `Game/Abstractions/` (Interfaces, versionsunabhängig) + `Game/V1_40_8/` (Implementierung, Patches).
- Module und Features sehen **nur Interfaces**, z. B. `ILevelLauncher.StartLevel(LevelRef, StartOptions)`, `ISongClock`, `IPoseSource`, `INoteEventSource`.
- Jeder Patch hat einen Header mit `Verified: 1.40.8`. `docs/game-hooks.md` listet alle Berührungspunkte → Port-Checkliste.

---

## 4. Deine Vorschläge – neu bewertet für die eigene Infrastruktur

| # | Feature | Machbar? | Aufwand (v1 → v2) | Ansatz in v2 |
|---|---|---|---|---|
| 1 | Force Start | ✅ | ●○○○○ → ●○○○○ | Host-Button → Server startet ohne Ready aller; Spieler ohne Map → Zuschauer/Lobby |
| 2 | Schnell zurück zur Lobby | ✅ | ●●○○○ → ●○○○○ | Server-Regel „alle fertig → sofort Ergebnis", Wartezeit pro Raum einstellbar, eigener Ergebnis-Screen mit „Zur Lobby"-Button |
| 3 | Zuschauen (hinter-rechts, Song synchron, umschalten) | ✅ | ●●●●○ → ●●●●○ | **Live-Replay:** Zuschauer lädt dieselbe Map lokal (ohne eigene Säbel/Score) mit den Einstellungen des Zielspielers; dessen Säbel/Kopf werden aus Posen gezeichnet, seine Treffer/Misses aus Noten-Ereignissen angewendet. Die eigene Position wird hinter-rechts versetzt |
| 4 | Level-Musik in der Lobby, synchron | ✅ | ●●●○○ → ●●○○○ | Lobby ist eigenes UI: Song lokal laden, `Position = Serverzeit − Startzeit`, abspielen; Lautstärke/aus |
| 5 | Mods wie IntroSkip für andere sperren | ⚠️ teilweise | ●●○○○ → ●●○○○ | Raum-Regeln + Mod-Liste im Handshake → **Server** verweigert „Bereit" bei verbotenen Mods; Soft-Disable-Adapter für bekannte Mods. **Kein echter Anti-Cheat** (manipulierte Clients können lügen) |
| 6 | Mitten im Song einsteigen (Practice) | ✅ | ●●●●● → ●●○○○ | Level mit Practice-Startzeit = aktuelle synchrone Song-Zeit starten; andere sehen dich sofort (Posen/Scores laufen ganz normal). Score-Upload aus |

### Details, die wichtig sind
- **Zuschauen & Verzögerung:** Posen kommen mit Netzwerk-Latenz an. Der Zuschauer läuft deshalb absichtlich ~100–150 ms hinter der Echtzeit (Puffer + Interpolation), damit Säbel und Noten zusammenpassen.
- **Zuschauen & Determinismus:** Noten-Positionen hängen von persönlichen Einstellungen ab (NJS/Reaktionszeit-Mods, Linkshänder-Modus, Spielerhöhe bei Wänden). Diese Werte werden beim Start mitgeschickt und vom Zuschauer übernommen. Bei Noodle/Chroma-Maps zuerst testen.
- **#5 und Fairness:** Weil alle Solo-Level spielen, sind dort sämtliche Gameplay-Mods aktiv. Die Regel-Liste sollte gängige Kandidaten vorschlagen (IntroSkip, NJS-Fixer usw.) und vom Host anpassbar sein.

---

## 5. Repository-Struktur

```
XC-BeatSaber/
├─ AGENTS.md · CLAUDE.md · PLAN.md · README.md · CHANGELOG.md
├─ Directory.Build.props · .editorconfig · XC.sln
├─ docs/
│  ├─ architecture.md          ← Schichten, Datenflüsse, Sequenzdiagramme
│  ├─ module-system.md         ← wie man ein neues XC-Modul baut
│  ├─ protocol.md              ← alle Pakete + REST-Endpunkte
│  ├─ game-hooks.md            ← alle Spiel-Berührungspunkte (verifizierte Versionen)
│  ├─ version-matrix.md        ← Spielversion ↔ Abhängigkeiten ↔ Adapter
│  ├─ server-operations.md     ← Docker, Ports, Konfiguration, Updates
│  ├─ updating-game-version.md ← Port-Checkliste
│  └─ features/*.md            ← Spezifikation pro Feature
├─ src/
│  ├─ XC.Protocol/             ← netstandard2.0, Pakete & Modelle (Client + Server)
│  ├─ XC.Core/                 ← net472, Framework-Plugin
│  │  ├─ Modules/ · UI/ · Config/ · Logging/ · Networking/ · Time/
│  │  └─ Game/ { Abstractions/, V1_40_8/ }
│  ├─ XC.Multiplayer/          ← net472, Modul-Plugin
│  │  ├─ Lobby/ · Session/ · Gameplay/ · Results/ · Avatars/
│  │  ├─ Features/ { ForceStart, QuickReturn, RoomRules, LobbyMusic, JumpIn, Spectate }
│  │  └─ Game/ { Abstractions/, V1_40_8/ }
│  └─ XC.Server/               ← .NET 10, Dockerfile
├─ third_party/LiteNetLib/      ← MIT, gebaut als XC.LiteNetLib
├─ tests/
│  ├─ XC.Protocol.Tests/       ← Roundtrip, Größen, Versionskompatibilität
│  └─ XC.Server.Tests/         ← Raum-/Start-Logik, Zeit-Sync
└─ tools/
   └─ XC.FakeClient/           ← Konsolen-Bot: tritt Räumen bei, wird bereit, sendet Scores/Posen
```

**`XC.FakeClient` ist wichtig:** Damit kannst du Multiplayer allein an einem PC testen (Bot-Mitspieler), und Claude Code kann Server-Abläufe ohne Spiel automatisch testen.

---

## 6. Roadmap

### 6.1 Aktueller Stand (25.11.2026)
| Bereich | Stand |
|---|---|
| `XC.Protocol` | ✅ 25 Pakete, Serialisierung, Zeit-Sync-Schätzer, 122 Tests |
| `XC.Server` | ✅ REST + UDP, Lobby (Host, Kick, Übergabe, Map, Ready), Runde (Laden, synchroner Start, Live-Scores, Ergebnisse), Force Start, sofort zurück, Rate-Limits, 44 Tests, Docker-Image |
| `XC.FakeClient` | ✅ `idle` + `smoke`; Smoke-Test gegen Docker-Container: 4 Bots, Start-Versatz ≤ 5 ms, Uhr-Streuung ≤ 7 ms |
| `XC.Core` (Spiel) | 🟢 läuft im Spiel (1.40.8, fpfc): Modulsystem (Auto-Discovery, An/Aus, Fehler-Isolation), XC-Menü mit Modul-Liste, Statuszeile und Einstellungsseiten pro Modul, JSON-Config, Netzwerk-Client; automatisch getestet (`module-toggle`) |
| `XC.Sample` | 🟡 baut, Beispielmodul |
| `XC.Multiplayer` (Spiel) | 🟢 Läuft im Spiel (fpfc, Homelab) mit **UI aus den Original-Multiplayer-Bildschirmen**: Lobby im MP+-Stil, Server-Browser, Quick Play, Beitritt per Code, Song-Browser/BetterSongSearch, BeatSaver-Download mit Fortschritt, Map-Weitergabe, synchroner Start mit Countdown, eigenes Pausemenü, Live-Rangliste (auch als Counters+-Zähler), Ergebnisse, Einsteigen, Avatare mit Bahnen/Galerie, Zuschauen mit Live-Replay, Song-Modi, Schwierigkeit/Modifier pro Spieler. 16 automatische Szenarien grün, auch mit Fremd-Mods (BSP, BSS, Chroma, Noodle, ME, Counters+, BeatLeader, ScoreSaber). **In VR noch nicht getestet** |
| Lobby/Komfort (25.11.) | ✅ Mittige Lobby-Leiste (Code verdeckt, neuer Code, öffentlich), Server-Browser, Quick Play, Start-Ablauf (Downloads ≤ 40 s, 5 s Countdown + Gong, READY/SET/GO), eigenes Pausenmenü (Song läuft weiter), Online-Knopf, XC-Einstellungen, Rangliste in der Lobby, BetterSongSearch-Knopf, Anordnung Lanes/Gallery auf gemeinsamem Ring. 13 Szenarien |
| Deployment Rootserver | ⏳ wartet auf Freigabe (Subdomain, UDP-Freigabe) |

**Arbeitsweise:** Entwicklung und Tests auf dem Homelab. Beat Saber 1.40.8 liegt dort (DepotDownloader, QR-Login), `game-hooks.md` ist geprüft. Spiel-Tests macht Erik unter Windows (VR oder fpfc). Der Server zieht erst zum Schluss auf den Rootserver.


Ehrlich vorweg: Das ist ein großes Projekt. Das **erste echte Ziel ist das MVP (Phasen 0–4)**: zusammen eine Custom-Map synchron spielen, mit Live-Scores und Ergebnis. Alles danach baut darauf auf.

### Phase 0 – Setup & Aufklärung
- [ ] Entscheidungen E1–E7 bestätigen
- [x] Beat Saber 1.40.8 + BSIPA, SiraUtil, BSML, SongCore (Homelab, zum Bauen)
- [ ] Gaming-PC: Visual Studio 2022/Rider + BeatSaberModdingTools, .NET SDK (für net472-Builds und .NET 10), Git; Claude Code im Repo
- [x] Spiel-DLLs mit ILSpy ansehen (nur lokal) → `docs/game-hooks.md` mit echten Signaturen gefüllt
- [x] Prüfen: LiteNetLib aus Quellcode als `XC.LiteNetLib` für net472 bauen (baut auch unter Linux)
- **Fertig, wenn:** Leeres Test-Plugin lädt im Spiel; `game-hooks.md` ist befüllt.

### Phase 1 – XC Core
- [x] Plugin-Grundgerüst, Logging, Config, Modul-Registry (`IXcModule`) – baut, nicht im Spiel getestet
- [x] XC-Menü-Button, Flow-Coordinator, Modul-Liste mit Schaltern, Aqua-Farben
- [x] Einstellungsseiten pro Modul (`AddSettingsView`) + Statuszeile (`IXcModuleStatus`)
- [x] Fehler-Isolation pro Modul (nicht im Spiel getestet)
- [x] Beispielmodul `XC.Sample` (Vorlage + Test des Systems)
- **Fertig, wenn:** Beispielmodul lässt sich im Spiel an-/abschalten; Doku `module-system.md` steht.

### Phase 2 – Protokoll, Server-Grundgerüst, Verbindung
- [x] `XC.Protocol` mit Handshake, Ping/Pong, Fehlermeldungen + Tests
- [x] `XC.Server`: REST `/status`, `/rooms`, UDP-Sessions, Docker-Image
- [ ] Deployment auf Rootserver (nach Freigabe)
- [x] Client: Verbindung, Zeit-Sync (`XcConnection`, spielunabhängig)
- [x] Verbindungsstatus im XC-Menü (Statuszeile des Moduls)
- [x] `XC.FakeClient` (verbinden, Raum betreten, Runde spielen)
- **Fertig, wenn:** Spiel + FakeClient im selben Raum, Zeit-Offset stabil (Streuung < ~10 ms).

### Phase 3 – Lobby
- [x] Server: Raum erstellen/beitreten per Code, Spielerliste, Host-Rechte (Kick, Host übergeben)
- [x] Client-UI dazu (XC-Menü → Multiplayer)
- [x] Server: Map-Auswahl (Host) + Schwierigkeit/Modifier, Bereit-Status
- [x] Client: Map-Auswahl-UI, Download fehlender Maps (BeatSaver) – automatisch getestet
- **Fertig, wenn:** Zwei Spieler sehen dieselbe Lobby, fehlende Map wird automatisch geladen.

### Phase 4 – Synchrones Spiel (MVP) + #1 Force Start + #2 Schnell zurück
- [x] Server: Start-Ablauf: Laden → „bereit" melden → Startzeit vom Server
- [x] Client: Level laden, synchron starten (Song wird bis zur Serverzeit gehalten, gemessen ~10 ms Frame-Raster, ausgeglichen)
- [x] Live-Scores an Server/Lobby, Ergebnisse in der Lobby
- [x] Live-Score-HUD im Level
- [x] Eigener Ergebnis-Screen, Raum-Einstellungen (Ergebnis-Wartezeit, Upload)
- [x] Server: Force Start, einstellbare Ergebnis-Wartezeit, „alle fertig → sofort weiter"
- [x] Pause-Verhalten nach E3; Score-Upload nach E4
- **Fertig, wenn:** 2+ Spieler starten mit < ~50 ms Versatz, sehen Live-Scores und kommen in < 5 s zurück in die Lobby. → **MVP erreicht**

### Phase 5 – Avatare (Posen)
- [x] Posen-Stream (Kopf + Hände, 84 Byte, 30 Hz), Interpolation – automatisch getestet (`mp-avatars`)
- [x] Einfache Avatare in Lobby und im Spiel (Platzierung neben dir). Offen: echte Avatar-Modelle (Custom Avatars)

### Phase 6 – #5 Raum-Regeln
- [x] Mod-Liste (`ClientMods`), Regel-Editor (Host), Server blockiert „Bereit", Anzeige in der Spielerliste – automatisch getestet (`mp-rules`)
- [x] Erster Soft-Disable-Adapter (IntroSkip 4.0.6) – automatisch getestet (`mp-introskip`)

### Phase 7 – #6 Einsteigen + #4 Lobby-Musik
- [x] „Einsteigen" während eines laufenden Levels (Practice ab synchroner Zeit), Score-Upload aus – automatisch getestet (`mp-jump-in`)
- [x] Lobby-Musik synchron, Lautstärke/aus (`LobbyMusicVolume`) – automatisch getestet

### Phase 8 – #3 Zuschauen (Live-Replay)
- [x] Zuschauer-Modus Stufe A (eigene Säbel/Score aus, keine Noten, Avatar des Zielspielers) – automatisch getestet (`mp-spectate`)
- [x] Stufe B: Noten-Ereignis-Stream (Live-Replay mit Noten) – automatisch getestet (`mp-spectate-replay`); mit Puffer-Verzögerung (0,75 s) und Level auf den Bahnen (echte Noten-Modelle, Wände)
- [x] Positionierung hinter-rechts, Umschalten zwischen Spielern (*Previous*/*Next*)
- [x] Tests mit Noodle/Chroma-Maps: 43a1f (Chroma + Noodle, v3) in Runde (`mp-map-share`) und beim Zuschauen mit Live-Replay (`mp-spectate-replay`) ohne Fehler; Maps mit Vivify werden bei der Weitergabe abgelehnt (lädt Asset-Bundles)

### Phase 9 – Polish & Release (privat für Freunde)
- [x] README/Installation (Release-Zip mit Anleitung, `tools/scripts/package_release.py`), CHANGELOG, Versions-Matrix
- [x] Kompatibilitätstests mit gängigen Mods (siehe version-matrix.md); Server-Betriebsdoku + `deploy/docker-compose.yml`
- [ ] Test in VR durch Erik, Umzug auf den Rootserver
- [ ] Optional: Verteilung über XC Conduit

### Ideen aus BeatUpRcelyte (Unlicense, Bericht vom 25.11.2026)
- [x] Download-Fortschritt pro Spieler in der Spielerliste (Status + Prozent, unzuverlässig mit Sequenznummer, Endzustand zuverlässig)
- [x] Map-Weitergabe zwischen Spielern (über den Server per HTTP statt Peer-to-Peer) für Maps, die nicht auf BeatSaver sind (Blöcke + SHA-256, Größenlimit, nur Mod-Requirements von einer Positivliste)
- [x] Schwierigkeit/Modifier pro Spieler (Raumoption) (gewählt in der Lobby; kein Wechsel während des Levels, Entscheidung 25.11.2026)
- [x] Weitere Song-Modi: Host, Abstimmung, reihum, zufälliger Spieler + Server-Song-Pool für Quick Play
- [x] Posen/Scores an überlastete Verbindungen auslassen, wenn deren Reliable-Queue staut
- [x] Wiederverbinden mit derselben User-ID ersetzt die alte Sitzung sofort
- [x] Host-Option: Countdown-Länge, Ergebnisse überspringen · [x] Option „Noten der anderen ausblenden" (*Others' notes*)

### Später
- Port auf 1.44.1 (neue Adapter `Game/V1_44_1`), weitere XC-Module, Steam-Ticket-Auth, Democracy-/Abstimmungs-Modus, Replays speichern (fällt aus dem Zuschauen fast gratis ab), Noten der anderen auf ihren Bahnen (braucht den Noten-Ereignis-Stream aus Phase 8 Stufe B).

---

## 7. Arbeitsweise mit Claude Code
1. Claude Code läuft **auf dem Gaming-PC** im Repo, weil Client-Builds die Spiel-DLLs brauchen (`BeatSaberDir` in `.csproj.user`, nicht im Git). Server und Protokoll lassen sich auch ohne Spiel bauen und testen.
2. Pro Phase/Feature: **erst Spezifikation** (`docs/features/<x>.md`), du gibst frei, dann Code.
3. Server-Logik wird mit Tests und dem FakeClient automatisch geprüft. Spiel-Tests machst du (VR oder `fpfc`), Logs aus `Logs\_latest.log` gehen an Claude Code.
4. Kleine Commits, Doku immer im selben Commit.

---

## 8. Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Großer Umfang (Lobby, UI, Avatare, Ergebnisse alles selbst) | Klarer MVP-Schnitt (Phase 4); Avatare/Zuschauen erst danach |
| Synchroner Start ungenau (Ladezeiten, Audio-Latenz) | Server-Startzeit mit Puffer + Zeit-Sync; Messung im Log; Feinkorrektur über Song-Zeit |
| Mods im Solo-Level verfälschen Fairness | Raum-Regeln (#5), Modifier-Erzwingung; klar als „Freundes-Fairness" kommunizieren |
| Ranglisten-Uploads aus MP-Runden | E4: Upload steuerbar, bei Practice immer aus |
| Zuschauen: Abweichungen bei Noodle/Chroma oder Spieler-Einstellungen | Einstellungen mitschicken; Fallback „nur Säbel/Score anzeigen" |
| LiteNetLib-Konflikt mit Spiel-DLL | Eigener Assembly-Name `XC.LiteNetLib` |
| Server-Sicherheit (offener UDP-Port) | Raum-Codes, Rate-Limits, Größenlimits, kein Vertrauen in Client-Daten für Server-Entscheidungen |
| Spiel-Updates | Adapter-Schicht + `game-hooks.md` + Port-Checkliste |

---

## 9. Quellen
- BeatSaberPlus / ChatPlexSDK_BS: https://github.com/hardcpp/BeatSaberPlus · https://github.com/hardcpp/ChatPlexSDK_BS/tree/master1.40.0-1.40.8
- MultiplayerCore (Branch-Stand): https://github.com/Goobwabber/MultiplayerCore
- BeatTogether Client/Server: https://github.com/BeatTogether/BeatTogether · https://github.com/BeatTogether/BeatTogether.DedicatedServer
- IntroSkip: https://github.com/Loloppe/Intro-Skip
- LiteNetLib: https://github.com/RevenantX/LiteNetLib
- BeatMods (Versionen 1.40.8): https://beatmods.com
- BSMG Wiki – PC Mod Development: https://bsmg.wiki/modding/pc/setup.html
