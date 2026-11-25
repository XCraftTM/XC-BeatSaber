# Feature: Synchrone Runde (MVP) inkl. #1 Force Start und #2 Schnell zurück

**Status:** Server + Protokoll umgesetzt und getestet. Client-Teil (Spiel) offen.

## Verhalten
Siehe [`protocol.md` → Runde](../protocol.md#runde-mvp-1-force-start-2-schnell-zurück). Kernregeln:
1. Host startet normal (alle ready) oder per **Force Start** (alle mit Map).
2. Server schickt `LoadLevel`. Clients laden das Level als **Solo-Level**, pausiert vor Song-Zeit 0, und melden `LevelLoaded`.
3. Server setzt `StartTimeServerMs = jetzt + 1500 ms`. Jeder Client startet die Musik, wenn `ServerTimeMs` diesen Wert erreicht.
4. Live-Scores ≈ 4 Hz (Sequenced). Am Ende `LevelFinished`.
5. Sobald alle fertig sind, kommt **sofort** `Results` (#2). Sonst nach `ResultsTimeoutSec` (Standard 10 s) ab dem ersten Ergebnis.
6. Client zeigt den XC-Ergebnis-Screen. „Zur Lobby" ist rein lokal, der Raum ist serverseitig schon in der Lobby.

## Config
Raum: `ResultsTimeoutSec`, `AllowScoreSubmission` (E4). Server: `LoadTimeoutSec`, `StartLeadMs`, `MaxRoundDurationMin`.

## Adapter (Client, offen; braucht game-hooks H2–H6, H11)
- `ILevelLauncher.StartLevel(LevelRef, LevelStartOptions)` mit Modifiern, ohne Score-Upload, wenn nicht erlaubt
- `ISongClock`: Song angehalten laden, bei Startzeit starten, Abweichung messen
- `IScoreSource`: Score-Snapshots für `ScoreUpdate`

## Tests
- Automatisch: `tests/XC.Server.Tests/RoundTests.cs`, `FakeClient --scenario smoke`
- Im Spiel (später, Erik): Raum per FakeClient erstellen (`--bots 2`), im Spiel beitreten, Map wählen, ready → Bots starten mit. Im Log nach `[XC.Multiplayer]` und „round starts at" suchen.
