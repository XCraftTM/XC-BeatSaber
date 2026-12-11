# Server Operations

## Ports
| Port | Protocol | Purpose | Exposure |
|---|---|---|---|
| 5180 | TCP/HTTP | REST (`/status`, `/rooms`) | **only** behind the reverse proxy (HTTPS) |
| 7650 | UDP | Real-time (ENet: Multiplayer + Voice) | forwarded directly in router/firewall (DNS-only, no Cloudflare proxy) |

On the root server (as of 2026-11-25), 5180/tcp and 7650/udp are free.

## Portainer / GHCR (recommended for the root server)
The GitHub Actions workflow `.github/workflows/server-image.yml` automatically builds `ghcr.io/xcrafttm/xc-server:latest` (publicly pullable without login). Simply paste [`deploy/stack.yml`](../deploy/stack.yml) into Portainer as a Stack—no extra environment variables are required. If Nginx Proxy Manager runs in Docker bridge mode and cannot reach `127.0.0.1`, change `127.0.0.1:5180:5180/tcp` to `172.17.0.1:5180:5180/tcp` or attach NPM's Docker network.

## Configuration
`src/XC.Server/appsettings.json`, section `XcServer`. Every setting can be overridden via environment variables, e.g., `XcServer__UdpPort=7650`.

| Key | Default | Description |
|---|---|---|
| `UdpPort` | 7650 | UDP port inside the container |
| `PublicUdpPort` | 0 | Port that clients should connect to if Docker/router remaps it (0 = same as `UdpPort`) |
| `MaxConnections` / `MaxRooms` / `MaxPlayersPerRoom` | 200 / 50 / 10 | Capacity limits |
| `LoadTimeoutSec` | 15 | Load timeout per round |
| `StartLeadMs` | 3500 | Lead time between `LevelStart` and song start (clients display "Ready, Set, Go" during this window) |
| `MapWaitSec` | 40 | After *Start*: maximum time to wait for map downloads |
| `StartCountdownSec` | 5 | Default lobby countdown for new rooms (host can configure 0–30 s; unready/leaving locked) |
| `MaxSharedMapMb` / `SharedMapCacheMb` / `SharedMapLifetimeMin` / `MapShareUploadTimeoutSec` | 50 / 300 / 60 / 60 | Map sharing: max size per map, total cache size, lifetime, upload wait timeout |
| `QuickPlayPartialReadyWaitSec` | 30 | Quick Play: start once at least half the players have been ready for this long |
| `SongPool` | 6 BeatSaver maps | Quick Play: list (`LevelId`, `SongName`, `SongAuthor`, `Mapper`, `Difficulties`) from which the server picks randomly when nobody suggests a song (filtered to difficulties allowed by the room). Empty = wait for a suggestion. Hashes change if a mapper updates their map. |
| `HandshakeTimeoutSec` | 5 | Time allowed until `Hello` |
| `EmptyRoomTimeoutSec` | 120 | Delete empty rooms after this duration |
| `MaxRoundDurationMin` | 30 | Safety net maximum round duration |
| `PacketsPerSecond` / `PacketBurst` | 120 / 240 | Per-connection rate limit |
| `TrustForwardedHeaders` | false | Trust `X-Forwarded-For` from the proxy (used for IP rate limiting on `POST /rooms`). Only enable when port 5180 is not directly reachable from the internet |
| `RoomCreationsPerMinute` | 10 | Room creations per IP per minute |

## Docker Compose (recommended for the root server)
```bash
git clone <repo> && cd XC-BeatSaber
docker compose -f deploy/docker-compose.yml up -d --build
```
Then create a proxy host in the reverse proxy (Nginx Proxy Manager) for `xc.<domain>` → `http://127.0.0.1:5180` with a Let's Encrypt certificate, and open 7650/udp in the firewall/router. In-game, set `ServerUrl` in `UserData/XC/XC.Multiplayer.json` to `https://xc.<domain>`.

## Homelab Development Server
On the homelab, `xc-server-dev` runs **without published ports** on the `npm_default` Docker network (the same network as the Sealskin container). The test game uses `ServerUrl = http://xc-server-dev:5180`. To update:
```bash
docker build -f src/XC.Server/Dockerfile -t xc-server:dev .
docker stop xc-server-dev && docker container rm xc-server-dev
docker run -d --name xc-server-dev --restart unless-stopped --network npm_default -e XcServer__LoadTimeoutSec=60 xc-server:dev
```

## Docker (manual)
```bash
docker build -f src/XC.Server/Dockerfile -t xc-server .
docker run -d --name xc-server --restart unless-stopped \
  -p 127.0.0.1:5180:5180/tcp \
  -p 7650:7650/udp \
  -e XcServer__TrustForwardedHeaders=true \
  xc-server
```
- Bind REST to `127.0.0.1` only (or attach the container to the proxy's Docker network) so it is only reachable via the proxy.
- Nginx Proxy Manager: proxy host `xc.<domain>` → `http://<host>:5180`, SSL via Let's Encrypt. WebSockets are not required.
- Map sharing uploads maps via `PUT /maps/{hash}` (up to `MaxSharedMapMb`, 50 MB): add `client_max_body_size 60m;` under *Advanced* in the proxy host if the proxy enforces a lower upload limit.
- Migration checklist: ports configured as above, players' `ServerUrl` set to `https://xc.<domain>`, `curl …/status`, smoke test with FakeClient, then an in-VR playtest.
- The container runs as the non-root user `app`. No state is persisted to disk; a restart clears all rooms.

## Verification
```bash
curl https://xc.<domain>/status
dotnet run --project tools/XC.FakeClient -- --http https://xc.<domain> --scenario smoke --bots 3
```
For the smoke test, the UDP port must be reachable externally. If `/status` reports the wrong `udpPort`, set `PublicUdpPort`.

## Updating
`git pull` → `docker build …` → `docker rm -f xc-server` → `docker run …` (active rooms are dropped).

> **Default public server:** `https://xcbsmp.xcrafttm.dev` (deployed via GHCR + Portainer + Nginx Proxy Manager; verified with `/status` and `XC.FakeClient --scenario smoke --bots 3`).
