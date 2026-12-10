# Multi-Version- & Quest-Architektur (Crossplay)

> **Status:** Architektur-Entscheidung getroffen (Option A: einheitlicher UDP-Transport)  
> **Ziel:** Einheitlicher Server (`XC.Server`) mit vollem Crossplay zwischen **PC** (`1.40.8`, `1.44.1`) und **Meta Quest** (`1.40.8`, `1.45.3`) für alle XC-Module (`XC.Core`, `XC.Multiplayer`, `XC.Voice`).

---

## 1. Ziel-Plattformmatrix

| Plattform | Runtime / Sprache | Mod-Stack | Zielversionen |
|---|---|---|---|
| **PC (Windows/Proton)** | Mono / C# (`net472`) | BSIPA, SiraUtil, BSML, SongCore | **1.40.8** (aktiv), **1.44.1** (geplant) |
| **Meta Quest (Android ARM64)** | IL2CPP / **C++20** | Scotland2, `beatsaber-hook`, `custom-types`, `lapiz`, Quest-`bsml`, Quest-`songcore` | **1.40.8** (Headset-Version, zuerst), **1.45.3** (neueste modbare Version) |
| **Server** | .NET 10 (Linux Docker) | ASP.NET Core Minimal API + ENet | plattformunabhängig (bedient alle Clients) |

---

## 2. Transport-Migration (Option A: Einheitlicher C/C++-UDP-Transport)

### Warum der Wechsel weg von LiteNetLib?
`LiteNetLib` ist eine reine C#-Bibliothek ohne wire-kompatible C++-Implementierung. Da Quest-Mods nativ in C++ laufen, brauchen PC, Quest und Server ein gemeinsames UDP-Wire-Protokoll.

### Gewählter Transport: **ENet**
- Schlanke, bewährte C-Bibliothek (MIT-Lizenz), unterstützt zuverlässige geordnete, zuverlässige ungeordnete und unzuverlässige sequenzierte Pakete auf mehreren Kanälen – exakt passend zu `DeliveryChannel`:
  - Kanal `0`: `ReliableOrdered` (Lobby, Start, Ergebnisse, Note-Events, Voice-Control)
  - Kanal `1`: `ReliableUnordered`
  - Kanal `2`: `Sequenced` (Posen, Live-Scores, Download-Fortschritt)
  - Kanal `3`: `Voice` (Opus-Audio-Frames, unzuverlässig/sequenziert)
- **Integration pro Plattform:**
  - **Quest (C++):** ENet direkt als C/C++-Submodul / QPM- oder CMake-Target einkompiliert (`third_party/enet/`).
  - **Server (.NET 10 / Linux):** Natives `libenet.so` (im Docker-Image aus `third_party/enet/` mitgebaut) + dünner P/Invoke-Wrapper hinter `UdpTransport`.
  - **PC-Client (`net472` / Windows):** Natives `enet.dll` (Windows x64, in `Libs/` ausgeliefert) + derselbe dünne P/Invoke-Wrapper in `XC.Core/Networking/`.
- **Regel aus `AGENTS.md §3` bleibt erhalten:** Nur `XC.Core.Networking` (bzw. `quest/xc-core`) und `XC.Server.Transport` kennen ENet; Protokoll und Spiellogik bleiben komplett transportunabhängig.

---

## 3. Protokoll-Parität zwischen C# und C++

Unser Binärprotokoll (`XC.Protocol`, Little-Endian, explizite Versionierung) eignet sich hervorragend für C++. Um stille Serialisierungsabweichungen bei 48+ Paketen auszuschließen:
1. **`XC.Protocol` (C#) bleibt die Referenz-Spezifikation.**
2. **`XC.Protocol.Tests` erzeugt goldene Binär-Testvektoren** (min/max-Samples aller Pakete + ältere Paketversionen) unter `protocol/vectors/`.
3. **`quest/xc-protocol`** enthält eine native C++20-Testsuite (läuft direkt auf Linux per `ctest`, ohne Quest-Gerät!), die jedes Paket gegen dieselben Testvektoren im Roundtrip prüft.

---

## 4. Repository-Layout

Die bestehenden `.NET`-Pfade unter `src/` bleiben intakt (keine unnötigen Brüche in `XC.sln`, `Dockerfile` oder `Client.Build.targets`); der Quest-Code liegt sauber getrennt unter `quest/`:

```text
XC-BeatSaber/
├─ src/                          ← .NET (Protokoll, Server, PC-Client)
│  ├─ XC.Protocol/               ← netstandard2.0 (Referenz-Protokoll)
│  ├─ XC.Server/                 ← .NET 10 (REST + ENet-UDP + Voice-Relay)
│  ├─ XC.Core/                   ← PC-Framework (net472)
│  ├─ XC.Multiplayer/            ← PC-Multiplayer (Game/V1_40_8/, später Game/V1_44_1/)
│  ├─ XC.Voice/                  ← PC-Voice-Chat (net472, geplant)
│  └─ XC.Sample/                 ← Beispielmodul
├─ quest/                        ← C++20 / QPM / CMake (Android ARM64, geplant)
│  ├─ xc-protocol/               ← C++-Serialisierung + Linux-CTest gegen protocol/vectors/
│  ├─ xc-core/                   ← Quest-Framework (Modulsystem, Menü, Config, ENet)
│  ├─ xc-multiplayer/            ← Quest-Multiplayer (game/v1_40_8/, game/v1_45_3/)
│  └─ xc-voice/                  ← Quest-Voice-Chat (Oboe/AudioRecord + libopus)
├─ protocol/
│  └─ vectors/                   ← Goldene Binär-Testvektoren (C# ↔ C++ Parität)
├─ third_party/
│  ├─ LiteNetLib/                ← (bis Abschluss Transport-Migration)
│  └─ enet/                      ← (nach Migration auf Option A)
├─ tests/                        ← .NET xUnit-Tests
├─ tools/                        ← XC.FakeClient, XC.TestHarness, harness/, scripts/
└─ deploy/                       ← docker-compose.yml
```

---

## 5. Multi-Version-Strategie (PC & Quest)

### PC (`1.40.8` + `1.44.1`)
- Vor dem Port auf `1.44.1` werden die letzten Regel-2-Abweichungen bereinigt (`IPlatformUserModel`, `IScoreSubmissionBlocker` und Versions-Installer komplett unter `Game/V1_40_8/`).
- Über ein MSBuild-Property (z. B. `-p:GameVersion=1.40.8` / `-p:GameVersion=1.44.1`) wird jeweils nur der passende Adapter-Ordner (`Game/V1_40_8/` bzw. `Game/V1_44_1/`) einkompiliert und das entsprechende `manifest.json` erzeugt.
- Checkliste pro neuer Spielversion: [`docs/updating-game-version.md`](./updating-game-version.md).

### Quest (`1.40.8` → `1.45.3`)
- Gleiches Adapter-Muster in C++ (`game/v1_40_8/`, `game/v1_45_3/`), gesteuert über CMake-Option `-DXC_GAME_VERSION=1.40.8` / `1.45.3` + separate `qpm.json`/Build-Profile.
- **Start mit Quest `1.40.8`**, weil diese Version bereits auf dem Headset installiert ist und die Spielklassen weitgehend zu PC `1.40.8` korrespondieren.
- **Schrittweiser Port:**
  1. `xc-protocol` (C++ + Linux-Testvektoren, ohne Quest-Build verifizierbar)
  2. `xc-core` (ENet-Client, Config, Modulsystem, XC-Menü)
  3. `xc-voice` (Opus + Voice-Lobby – sofort mit PC testbar!)
  4. `xc-multiplayer` (Lobby, BeatSaver/Map-Share, synchroner Solo-Start, Avatare, Spectate)
  5. Port auf Quest `1.45.3` (Adapter `game/v1_45_3/`).
