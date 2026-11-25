# Changelog

## [Unveröffentlicht] – 0.1.0
### Neu
- `XC.Protocol`: Binär-Serialisierung (`XcWriter`/`XcReader`, Bounds-Checks), 25 Pakete (Handshake, Zeit-Sync, Lobby, Runde), Modelle, `ClockSyncEstimator`.
- `XC.Server` (.NET 10): REST (`/status`, `/rooms`, `/rooms/{code}`), UDP-Transport (LiteNetLib), Räume mit Host-Rechten, Kick, Host-Übergabe, Level-Auswahl, Ready, Runden-Ablauf mit synchronem Start, Live-Score-Relay, Ergebnissen, **Force Start (#1)** und **sofort zurück zur Lobby (#2)**, Rate-Limits, Docker-Image.
- `XC.Core/Networking` + `Time`: spielunabhängiger Client (`XcConnection`) mit Handshake und Zeit-Sync.
- `XC.FakeClient`: Bot-Spieler, Modi `idle` und `smoke`.
- `third_party/LiteNetLib` 1.2.0 als `XC.LiteNetLib` (net472 + netstandard2.0).
- `XC.Core` (BSIPA-Plugin): Modulsystem mit Auto-Discovery, An/Aus ab dem nächsten Szenenwechsel, Fehler-Isolation, XC-Menü-Button mit Modul-Liste, JSON-Config unter `UserData/XC/`.
- `XC.Sample`: Beispielmodul.
- `docs/game-hooks.md`: geprüfte Signaturen für 1.40.8.
- Tests: 122 Protokoll-Tests, 44 Server-Tests (inkl. End-to-End über echtes UDP).
