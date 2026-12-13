# Version Matrix

| Game Version | Platform | Status | Mod Stack | Adapter |
|---|---|---|---|---|
| **1.40.8** | PC (Steam/Oculus) | 🟢 active (fpfc tested, VR tested) | BSIPA 4.3.6 · SiraUtil 3.2.1 · BSML 1.12.5 · SongCore 3.15.3 · System.IO.Compression 4.6.57 | `src/XC.Multiplayer/Game/V1_40_8` (`-p:GameVersion=1.40.8`) |
| **1.44.1** | PC (Steam/Oculus, Unity 6 `6000.0.40f1`) | 🟢 active (fpfc tested: 13/13 core scenarios, 411/411 steps) | BSIPA 4.3.7 · SiraUtil 3.3.1 · BSML 1.14.1 · SongCore 3.16.0 · System.IO.Compression 4.6.57 | Multi-version MSBuild (`-p:GameVersion=1.44.1`, `BS_1_44_1`) |
| **1.40.8** | Meta Quest | 🟢 active (full PC parity, Quest 3 E2E tested, `.qmod` packaged) | Scotland2 `0.1.7` · beatsaber-hook `6.4.2` · custom-types `0.18.4` · bsml `0.4.55` · songcore `1.1.26` · web-utils `0.6.10` · zip `1.7.4` (bundled) · Opus `1.5.2` · AAudio API 29 · NDK r27d | `quest/xc-core` (`--game-version 1.40.8`) |
| **1.45.3** | Meta Quest (`1.45.3_30054`, Unity 6.3) | 🟢 built & ELF-verified (`.qmod` packaged, on-device VR test pending) | Scotland2 `0.1.7` · beatsaber-hook `9.4.3` · flamingo `1.3.1` (`^1.2.1`) · custom-types `0.21.2` · paper2_scotland2 `4.8.0` · bsml `0.6.8` · lapiz `0.3.7` · songcore `1.3.7` · bs-cordl `4503.0.0` · zip `1.7.4` (bundled) · Android JNI `HttpURLConnection` (no `web-utils`) · Opus `1.5.2` · AAudio API 29 · NDK r29 (C++23) | `quest/xc-core/versions/1.45.3` (`--game-version 1.45.3`, `XC_BS_1_45_3`) |

**Optional Quest integration (`1.40.8` only):** the Qounters++ bridge `quest/xc-qounters` (`libxc-qounters.so`, embedded in `libxc-core.so`, see [`features/qounters-live-ranking.md`](./features/qounters-live-ranking.md)) is built against qounters++ `1.1.5` · metacore `1.6.3` · rapidjson-macros `2.1.0` · config-utils `2.0.3` · bsml `0.4.55` · custom-types `0.18.4` · beatsaber-hook `6.4.2` · bs-cordl `4008.0.0` · paper2_scotland2 `4.8.0` · Scotland2 `0.1.7`. None of them becomes a dependency of the XC `.qmod`: the bridge is only loaded when Qounters++ `1.1.5` is installed (other versions are refused). Added 2026-12-13 (approved by Erik).

Verified on 2026-11-25 via the BeatMods API:
`https://beatmods.com/api/mods?gameName=BeatSaber&gameVersion=1.40.8&status=verified&platform=steampc`
Download URL pattern: `https://beatmods.com/cdn/mod/<zipHash>.zip`

| Mod | Download |
|---|---|
| BSIPA 4.3.6 | https://beatmods.com/cdn/mod/22ddb9499bf8b308ea30d2b555172baf.zip |
| SiraUtil 3.2.1 | https://beatmods.com/cdn/mod/5b90d82d3a9c095747c0ec8cde199d4c.zip |
| BSML 1.12.5 | https://beatmods.com/cdn/mod/ce406862c55fdc1b572f99f8e4dbd1eb.zip |
| SongCore 3.15.3 | https://beatmods.com/cdn/mod/146b940124681179768738b8ab336103.zip |

Verified on 2026-12-12 for **Beat Saber 1.44.1** (Unity `6000.0.40f1`, Steam Manifest `7621452421350879947`):
`https://beatmods.com/api/mods?gameName=BeatSaber&gameVersion=1.44.1&status=verified&platform=steampc`

| Mod | Download |
|---|---|
| BSIPA 4.3.7 | https://beatmods.com/cdn/mod/947774ef1010ff809ae05e345e269a90.zip |
| SiraUtil 3.3.1 | https://beatmods.com/cdn/mod/ae14f7d3192a919d5d996c802fbde037.zip |
| BSML 1.14.1 | https://beatmods.com/cdn/mod/46149d03f8549e07f2c88fefde4337b2.zip |
| SongCore 3.16.0 | https://beatmods.com/cdn/mod/0af9c0a03074c17ca15c1b667a0e30c8.zip |
| System.IO.Compression 4.6.57 | https://beatmods.com/cdn/mod/a4e9e26f61967e56168e08eecb01ab88.zip |
| System.IO.Compression.FileSystem 4.7.3056 | https://beatmods.com/cdn/mod/e19f6fd395d54de7bfcbbbe3084dea28.zip |

## Compatibility (automatically tested, homelab, fpfc)
All 18 harness scenarios pass with these additional mods installed (2026-11-25):

| Mod | Version | Result |
|---|---|---|
| BetterSongList | 0.4.2 | ✅ |
| BetterSongSearch | 0.8.1 | ✅ (lobby button opens BSS, `mp-lobby-ui`) |
| Counters+ | 2.3.11 (GitHub, for 1.40.0) | ✅ "XC Live" counter (`mp-round`) |
| BeatSaberPlus | 6.4.5 | installed (reference/inspiration), regression passes alongside it |
| Chroma / NoodleExtensions / MappingExtensions | 2.9.20 / 1.7.18 / 1.7.6 (+ Heck 1.7.14, CustomJSONData 2.6.8, LookupID 1.0.1) | ✅ Noodle/Chroma map 43a1f in round and while spectating (`mp-map-share`, `mp-spectate-replay`) |
| PlaylistManager (+ BeatSaberPlaylistsLib 1.7.2, BeatSaverSharp 3.4.5, ImageSharp 2.0.0) | 1.7.3 | ✅ |
| HitScoreVisualizer | 3.5.3 | ✅ |
| SongPlayHistory (+ BS Utils 1.14.2, Ini Parser 2.5.9) | 2.2.3 | ✅ |
| IntroSkip | 4.0.6 | ✅ + soft-disable adapter |
| SongDetailsCache (+ protobuf-net 3.0.102) | 1.4.0 | ✅ |
| ScoreSaber / BeatLeader (+ LeaderboardCore 1.7.0) | 3.3.17 / 0.9.33 | installed, regression passes alongside them (leaderboard tab in lobby); login/upload not tested |

Quest `1.40.8` (Quest 3, 2026-12-13):

| Mod | Version | Result |
|---|---|---|
| Qounters++ (+ MetaCore 1.6.3) | 1.1.5 | 🟢 "XC Live Ranking" counter verified on Quest 3 with the dev harness (round with the counter, round without it, spectating); the template's click path in the Qounters++ editor is not yet confirmed by hand |

Not tested: Camera2, Custom Avatars, saber mods (should automatically apply to other players via the saber prefab).

## Game Download (Steam, local only, never in repo)
- App `620980`, Depot `620981`, Manifest for 1.40.8: **`8437413909225671968`**
- App `620980`, Depot `620981`, Manifest for 1.44.1: **`7621452421350879947`**
  (Source: BSManager `assets/jsons/bs-versions.json`; verified via Steam DepotDownloader).
- DepotDownloader 3.4.0:
  ```bash
  ./DepotDownloader -app 620980 -depot 620981 -manifest 8437413909225671968 -qr -os windows -dir BeatSaber-1.40.8
  ```
  `-qr` displays a QR code for the Steam mobile app so no password is required.

## Server / Tooling
| Component | Version |
|---|---|
| .NET SDK | 10.0 (tested with 10.0.404) |
| ENet-CSharp | 2.4.8 (MIT, PC as `xc_enet.dll` + embedded `third_party/enet/ENet.cs`, Server via NuGet, `third_party/enet/enet.h` for Quest C++) |
| Concentus | 2.2.3 (BSD-3-Clause, pure-managed Opus `net452`/`net8.0` for `XC.Voice` & `XC.FakeClient`, including `System.Memory`/`Buffers`/`Numerics.Vectors`/`Unsafe` shims under Mono) |
| xUnit | 2.9.3, Runner 3.1.5, Test SDK 18.12.0 |
