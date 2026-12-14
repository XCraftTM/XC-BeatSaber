# XC for Beat Saber

Modular Beat Saber mod framework (**XC Core**) with custom multiplayer (**XC Multiplayer**), standalone voice chat (**XC Voice**), and its own dedicated ENet server (**XC Server**).

**Target versions:** PC **1.40.8** (active) & **1.44.1** (active, Unity 6) · Meta Quest **1.40.8** (active) & **1.45.3** (active, Unity 6.3 / NDK r29).

> **Status (`0.3.0`):** `XC.Core`, `XC.UI`, `XC.Multiplayer`, `XC.Voice`, `XC.Gamepad` (PC), and `XC.Server` are built and packaged across **PC 1.40.8**, **PC 1.44.1 (Unity 6)**, **Meta Quest 1.40.8**, and **Meta Quest 1.45.3 (Unity 6.3)** (crossplay over unified **ENet** transport) — verified with 460 .NET unit tests, C++ host tests, UI parity checks, and live PC ↔ Quest 3 crossplay tests (`XC.UI` 3-screen Lobby, Sticky Ready across song changes & rounds, Server Browser, Quick Play, native Solo Left Screen & SongCore selector, BeatSaver cover & auto-download, map sharing, synchronized starts, Live Scores, real non-simplified remote walls & avatars with occluded Pill nametags, Live-Replay Spectating, Lobby Music, Room Rules, live REST/ENet Server Health Strip, MP ↔ Voice server sync, anti-spam Error Modals, Opus Voice Chat, and PC Gamepad/No-VR mode). Details: [`PLAN.md`](./PLAN.md), [`docs/test-harness.md`](./docs/test-harness.md).

## Quick Start (Without Game Files)

```bash
dotnet test XC.NoGame.slnf                                              # protocol + server tests (no Beat Saber install required)
dotnet build XC.sln                                                     # full build incl. plugins (requires BeatSaberDir, see AGENTS.md §4.1)
dotnet run --project src/XC.Server                                      # server: REST :5180, ENet UDP :7650
dotnet run --project tools/XC.FakeClient -- --scenario smoke --bots 3   # automated test round
dotnet run --project tools/XC.FakeClient -- --bots 2                    # keep bots online and print room code
docker build -f src/XC.Server/Dockerfile -t xc-server .
```

## Hosting `XC.Server` (Docker / Portainer)

Pre-built images are published automatically via GitHub Actions to GHCR:

```text
ghcr.io/xcrafttm/xc-server:latest
```

Paste [`deploy/stack.yml`](./deploy/stack.yml) into Portainer (or run `docker compose -f deploy/stack.yml up -d`). Expose `5180/tcp` through a reverse proxy (HTTPS, `client_max_body_size 60m;` for map sharing) and open `7650/udp` directly in your firewall (DNS-only, no Cloudflare proxy). See [`docs/server-operations.md`](./docs/server-operations.md) for details.

## Packaging Player Releases (PC ZIP & Quest `.qmod`)

```bash
python3 tools/scripts/package_release.py --game-version 1.40.8                                   # -> ../dist/XC-<version>-BeatSaber-1.40.8.zip
python3 tools/scripts/package_release.py --game-version 1.44.1 --bs-dir ../BeatSaber-1.44.1      # -> ../dist/XC-<version>-BeatSaber-1.44.1.zip
python3 tools/scripts/package_qmod.py --game-version 1.40.8                                      # -> ../dist/XC-<version>-Quest-1.40.8.qmod
python3 tools/scripts/package_qmod.py --game-version 1.45.3                                      # -> ../dist/XC-<version>-Quest-1.45.3.qmod
```

- **PC ZIP:** includes `Plugins/XC.Core.dll`, `Plugins/XC.Multiplayer.dll`, `Plugins/XC.Voice.dll`, `Libs/XC.Protocol.dll`, `Libs/Concentus.dll` (+ runtime deps), `Libs/Native/xc_enet.dll`, and `XC-INSTALL.txt`. Development-only plugins (`XC.TestHarness`, `XC.Sample`) are **never** packaged.
- **Quest `.qmod`:** Scotland2 package bundling `mod.json` (with exact QPM dependency URLs), `cover.png`, `libxc-core.so` (`lateModFiles` -> `mods/`), and `libzip.so` (`libraryFiles`), automatically validated against ELF `DT_NEEDED` entries.

## Documentation

| File | Contents |
|---|---|
| [`AGENTS.md`](./AGENTS.md) | Project rules for humans and AI assistants |
| [`PLAN.md`](./PLAN.md) | Architecture plan, roadmap, and current status |
| [`CHANGELOG.md`](./CHANGELOG.md) | Detailed list of changes |
| [`docs/architecture.md`](./docs/architecture.md) | System structure and data flows |
| [`docs/module-system.md`](./docs/module-system.md) | `XC.Core` module API, lifecycle, and isolation |
| [`docs/protocol.md`](./docs/protocol.md) | Binary packets, flows, and REST endpoints |
| [`docs/server-operations.md`](./docs/server-operations.md) | Running `XC.Server` (Portainer, GHCR, ports, reverse proxy) |
| [`docs/game-hooks.md`](./docs/game-hooks.md) | Verified Beat Saber hooks and signatures (`1.40.8` & `1.44.1`) |
| [`docs/version-matrix.md`](./docs/version-matrix.md) | Game versions vs. mod dependencies (PC & Quest) |
| [`docs/features/voice-chat.md`](./docs/features/voice-chat.md) | Specification for the standalone voice chat module (`XC.Voice`) |
| [`docs/quest-architecture.md`](./docs/quest-architecture.md) | Quest port (`1.40.8`, `1.45.3`), PC `1.44.1`, and ENet crossplay |
| [`docs/windows-dev.md`](./docs/windows-dev.md) | Developing and VR-testing on Windows |

## License

This project is licensed under the **GNU General Public License v3.0** — see [`LICENSE`](./LICENSE).
Third-party components: `third_party/enet` (MIT), `Concentus` (BSD-3-Clause), Google Material Design Icons (Apache-2.0).
