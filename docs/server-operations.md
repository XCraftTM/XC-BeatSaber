# Server-Betrieb

## Ports
| Port | Protokoll | Zweck | Freigabe |
|---|---|---|---|
| 5180 | TCP/HTTP | REST (`/status`, `/rooms`) | **nur** über den Reverse-Proxy (HTTPS) |
| 7650 | UDP | Echtzeit (ENet: Multiplayer + Voice) | direkt im Router/Firewall freigegeben (DNS-Only, kein Cloudflare-Proxy) |

Auf dem Rootserver (Stand 25.11.2026) sind 5180/tcp und 7650/udp frei.

## Portainer / GHCR (empfohlen für den Rootserver)
Der GitHub-Actions-Workflow `.github/workflows/server-image.yml` baut automatisch `ghcr.io/xcrafttm/xc-server:latest` (öffentlich ohne Login pullbar). Einfach [`deploy/stack.yml`](../deploy/stack.yml) in Portainer als Stack einfügen (falls Nginx Proxy Manager im Docker-Bridge-Netz läuft, `XC_HTTP_BIND=172.17.0.1` setzen oder das Proxy-Netz anhängen).

## Konfiguration
`src/XC.Server/appsettings.json`, Abschnitt `XcServer`. Jeder Wert lässt sich per Umgebungsvariable überschreiben, z. B. `XcServer__UdpPort=7650`.

| Schlüssel | Standard | Bedeutung |
|---|---|---|
| `UdpPort` | 7650 | UDP-Port im Container |
| `PublicUdpPort` | 0 | Port, den Clients nutzen sollen, falls Docker/Router umleiten (0 = gleich) |
| `MaxConnections` / `MaxRooms` / `MaxPlayersPerRoom` | 200 / 50 / 10 | Kapazität |
| `LoadTimeoutSec` | 15 | Ladezeit pro Runde |
| `StartLeadMs` | 3500 | Vorlauf zwischen `LevelStart` und Song-Start (darin zeigen die Clients „Ready, Set, Go") |
| `MapWaitSec` | 40 | Nach *Start*: so lange wird auf Map-Downloads gewartet |
| `StartCountdownSec` | 5 | Standard-Lobby-Countdown neuer Räume (Host kann 0–30 s einstellen; Unready/Verlassen gesperrt) |
| `MaxSharedMapMb` / `SharedMapCacheMb` / `SharedMapLifetimeMin` / `MapShareUploadTimeoutSec` | 50 / 300 / 60 / 60 | Map-Weitergabe: Größe pro Map, Speicher gesamt, Lebensdauer, Wartezeit auf den Upload |
| `QuickPlayPartialReadyWaitSec` | 30 | Quick Play: Start auch, wenn mindestens die Hälfte so lange bereit ist |
| `SongPool` | 6 BeatSaver-Maps | Quick Play: Liste (`LevelId`, `SongName`, `SongAuthor`, `Mapper`, `Difficulties`), aus der der Server zufällig wählt, wenn niemand einen Song vorschlägt (nur Schwierigkeiten, die der Raum erlaubt). Leer = auf einen Vorschlag warten. Hashes ändern sich, wenn ein Mapper seine Map aktualisiert. |
| `HandshakeTimeoutSec` | 5 | Zeit bis `Hello` |
| `EmptyRoomTimeoutSec` | 120 | Leere Räume löschen |
| `MaxRoundDurationMin` | 30 | Sicherheitsnetz |
| `PacketsPerSecond` / `PacketBurst` | 120 / 240 | Rate-Limit pro Verbindung |
| `TrustForwardedHeaders` | false | `X-Forwarded-For` vom Proxy vertrauen (für das IP-Limit bei `POST /rooms`). Nur aktivieren, wenn 5180 nicht direkt aus dem Internet erreichbar ist |
| `RoomCreationsPerMinute` | 10 | Räume pro IP und Minute |

## Docker Compose (empfohlen für den Rootserver)
```bash
git clone <repo> && cd XC-BeatSaber
docker compose -f deploy/docker-compose.yml up -d --build
```
Danach im Reverse-Proxy (Nginx Proxy Manager) einen Proxy-Host `xc.<domain>` → `http://127.0.0.1:5180` mit Let's-Encrypt-Zertifikat anlegen und 7650/udp in Firewall/Router freigeben. Im Spiel `ServerUrl` in `UserData/XC/XC.Multiplayer.json` auf `https://xc.<domain>` setzen.

## Homelab-Entwicklungsserver
Auf dem Homelab läuft `xc-server-dev` **ohne veröffentlichte Ports** im Docker-Netz `npm_default` (dasselbe wie der Sealskin-Container). Das Testspiel nutzt `ServerUrl = http://xc-server-dev:5180`. Aktualisieren:
```bash
docker build -f src/XC.Server/Dockerfile -t xc-server:dev .
docker stop xc-server-dev && docker container rm xc-server-dev
docker run -d --name xc-server-dev --restart unless-stopped --network npm_default -e XcServer__LoadTimeoutSec=60 xc-server:dev
```

## Docker (manuell)
```bash
docker build -f src/XC.Server/Dockerfile -t xc-server .
docker run -d --name xc-server --restart unless-stopped \
  -p 127.0.0.1:5180:5180/tcp \
  -p 7650:7650/udp \
  -e XcServer__TrustForwardedHeaders=true \
  xc-server
```
- REST nur an `127.0.0.1` binden (oder ins Docker-Netz des Proxys hängen), damit es nur über den Proxy erreichbar ist.
- Nginx Proxy Manager: Proxy-Host `xc.<domain>` → `http://<host>:5180`, SSL per Let's Encrypt. WebSockets sind nicht nötig.
- Map-Weitergabe lädt Maps per `PUT /maps/{hash}` hoch (bis `MaxSharedMapMb`, 50 MB): im Proxy-Host unter *Advanced* `client_max_body_size 60m;` setzen, falls der Proxy kleinere Uploads begrenzt.
- Checkliste Umzug: Ports wie oben, `ServerUrl` der Spieler auf `https://xc.<domain>`, `curl …/status`, Smoke-Test mit dem FakeClient, danach ein Spieltest in VR.
- Container läuft als Nicht-Root-Benutzer `app`. Kein Zustand auf der Platte, ein Neustart löscht alle Räume.

## Prüfen
```bash
curl https://xc.<domain>/status
dotnet run --project tools/XC.FakeClient -- --http https://xc.<domain> --scenario smoke --bots 3
```
Für den Smoke-Test muss der UDP-Port von außen erreichbar sein. Zeigt `/status` einen falschen `udpPort`, `PublicUdpPort` setzen.

## Update
`git pull` → `docker build …` → `docker rm -f xc-server` → `docker run …` (laufende Räume gehen verloren).

> **Deployment auf den Rootserver ist noch nicht passiert.** Nach AGENTS.md §7 nur nach Freigabe durch Erik.
