# Feature: Synchronized Round (MVP) incl. #1 Force Start and #2 Quick Return

**Status:** Server + protocol implemented and tested. Client side (in-game) pending.

## Behavior
See [`protocol.md` → Round](../protocol.md#round-mvp-1-force-start-2-quick-return). Core rules:
1. Host starts normally (everyone ready) or via **Force Start** (everyone who has the map).
2. Server sends `LoadLevel`. Clients load the level as a **solo level**, held before song time 0, and report `LevelLoaded`.
3. Server sets `StartTimeServerMs = now + 1500 ms`. Each client starts the music when `ServerTimeMs` reaches that value.
4. Live scores ≈ 4 Hz (Sequenced). At completion, `LevelFinished`.
5. Once everyone finishes, `Results` arrives **immediately** (#2). Otherwise after `ResultsTimeoutSec` (default 10 s) from the first result.
6. Client displays the XC results screen. "Back to Lobby" is purely local; server-side, the room is already back in the lobby.

## Config
Room: `ResultsTimeoutSec`, `AllowScoreSubmission` (E4). Server: `LoadTimeoutSec`, `StartLeadMs`, `MaxRoundDurationMin`.

## Adapter (Client, pending; requires game-hooks H2–H6, H11)
- `ILevelLauncher.StartLevel(LevelRef, LevelStartOptions)` with modifiers, without score submission when disallowed
- `ISongClock`: load song paused, start at target start time, measure drift
- `IScoreSource`: score snapshots for `ScoreUpdate`

## Tests
- Automated: `tests/XC.Server.Tests/RoundTests.cs`, `FakeClient --scenario smoke`
- In-game (later, Erik): create a room via FakeClient (`--bots 2`), join in-game, pick a map, ready up → bots start alongside you. Check the log for `[XC.Multiplayer]` and `"round starts at"`.
