# Versions-Matrix

| Spielversion | Plattform | Status | Mod-Stack | Adapter |
|---|---|---|---|---|
| **1.40.8** | PC (Steam/Oculus) | 🟢 aktiv (fpfc getestet, VR offen) | BSIPA 4.3.6 · SiraUtil 3.2.1 · BSML 1.12.5 · SongCore 3.15.3 · System.IO.Compression 4.6.57 | `src/XC.Multiplayer/Game/V1_40_8` |
| **1.44.1** | PC | 📋 geplant (Phase 13) | BeatMods prüfen | `src/XC.Multiplayer/Game/V1_44_1` (geplant) |
| **1.40.8** | Meta Quest | 📋 geplant (Phase 14, zuerst – auf Headset installiert) | Scotland2 · beatsaber-hook · custom-types · lapiz · bsml · songcore | `quest/.../game/v1_40_8` (geplant) |
| **1.45.3** | Meta Quest | 📋 geplant (Phase 14, neueste modbare Version) | Scotland2 (1.45.3) | `quest/.../game/v1_45_3` (geplant) |

Geprüft am 25.11.2026 über die BeatMods-API:
`https://beatmods.com/api/mods?gameName=BeatSaber&gameVersion=1.40.8&status=verified&platform=steampc`
Download-Muster: `https://beatmods.com/cdn/mod/<zipHash>.zip`

| Mod | Download |
|---|---|
| BSIPA 4.3.6 | https://beatmods.com/cdn/mod/22ddb9499bf8b308ea30d2b555172baf.zip |
| SiraUtil 3.2.1 | https://beatmods.com/cdn/mod/5b90d82d3a9c095747c0ec8cde199d4c.zip |
| BSML 1.12.5 | https://beatmods.com/cdn/mod/ce406862c55fdc1b572f99f8e4dbd1eb.zip |
| SongCore 3.15.3 | https://beatmods.com/cdn/mod/146b940124681179768738b8ab336103.zip |

## Kompatibilität (automatisch getestet, Homelab, fpfc)
Alle 18 Harness-Szenarien laufen grün mit diesen zusätzlich installierten Mods (25.11.2026):

| Mod | Version | Ergebnis |
|---|---|---|
| BetterSongList | 0.4.2 | ✅ |
| BetterSongSearch | 0.8.1 | ✅ (Lobby-Knopf öffnet BSS, `mp-lobby-ui`) |
| Counters+ | 2.3.11 (GitHub, für 1.40.0) | ✅ Zähler „XC Live“ (`mp-round`) |
| BeatSaberPlus | 6.4.5 | installiert (Vergleich/Inspiration), Regression läuft mit |
| Chroma / NoodleExtensions / MappingExtensions | 2.9.20 / 1.7.18 / 1.7.6 (+ Heck 1.7.14, CustomJSONData 2.6.8, LookupID 1.0.1) | ✅ Noodle-/Chroma-Map 43a1f in Runde und beim Zuschauen (`mp-map-share`, `mp-spectate-replay`) |
| PlaylistManager (+ BeatSaberPlaylistsLib 1.7.2, BeatSaverSharp 3.4.5, ImageSharp 2.0.0) | 1.7.3 | ✅ |
| HitScoreVisualizer | 3.5.3 | ✅ |
| SongPlayHistory (+ BS Utils 1.14.2, Ini Parser 2.5.9) | 2.2.3 | ✅ |
| IntroSkip | 4.0.6 | ✅ + Soft-Disable-Adapter |
| SongDetailsCache (+ protobuf-net 3.0.102) | 1.4.0 | ✅ |
| ScoreSaber / BeatLeader (+ LeaderboardCore 1.7.0) | 3.3.17 / 0.9.33 | installiert, Regression läuft mit (Ranglisten-Tab in der Lobby); Login/Upload nicht getestet |

Nicht getestet: Camera2, Custom Avatars, Saber-Mods (sollten über das Saber-Prefab automatisch auch für Mitspieler gelten).

## Spiel-Download (Steam, nur lokal, nie ins Repo)
- App `620980`, Depot `620981`, Manifest für 1.40.8: **`8437413909225671968`**
  (Quelle: BSManager `assets/jsons/bs-versions.json`; nicht gegen SteamDB gegengeprüft).
- DepotDownloader 3.4.0:
  ```bash
  ./DepotDownloader -app 620980 -depot 620981 -manifest 8437413909225671968 -qr -os windows -dir BeatSaber-1.40.8
  ```
  `-qr` zeigt einen QR-Code für die Steam-App, dann ist kein Passwort nötig.

## Server / Werkzeuge
| Teil | Version |
|---|---|
| .NET SDK | 10.0 (getestet mit 10.0.404) |
| ENet-CSharp | 2.4.8 (MIT, PC als `xc_enet.dll` + eingebettetes `third_party/enet/ENet.cs`, Server via NuGet, `third_party/enet/enet.h` für Quest C++) |
| Concentus | 2.2.3 (BSD-3-Clause, pure-managed Opus `net452`/`net8.0` für `XC.Voice` & `XC.FakeClient`, inkl. `System.Memory`/`Buffers`/`Numerics.Vectors`/`Unsafe`-Shims unter Mono) |
| xUnit | 2.9.3, Runner 3.1.5, Test SDK 18.12.0 |
