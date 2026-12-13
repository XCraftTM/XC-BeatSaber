# XC Protocol

> The source of truth is the code in `src/XC.Protocol/`. This file describes it for humans and AIs.
> **Protocol version:** `ProtocolInfo.ProtocolVersion = 1` · **As of:** 0.2.1

## 1. Transport

| | |
|---|---|
| REST | HTTP(S), JSON. Runs behind the reverse proxy (default internal port `5180`) |
| Real-time | UDP via **ENet** (`ENet-CSharp` 2.4.8 on PC/server + `third_party/enet/enet.h` for Quest C++), default port `7650` |
| Connection key | `ProtocolInfo.EnetConnectionMagic = 0x58435031` (`"XCP1"`, 32-bit ENet connect data, filters unrelated UDP traffic) |
| Max. packet size | 32768 bytes incl. header (ENet fragments reliable packets automatically; needed for `ClientMods`) |
| Time | Server time = Unix time in **ms** at server startup + monotonic stopwatch (`long`) |

### Frame Format
```
ushort PacketId · byte PacketVersion · Payload…
```
- All **Little Endian**. Strings: `uint16` byte length + UTF-8 (limits in characters, checked when reading and writing).
- Bool = 1 byte (0/1, anything else is invalid). Enums = 1 byte, only defined values allowed (exception: `ErrorCode` and `ModifierFlags`, which pass through unknown values so newer servers/clients can add new values).
- **Versioning:** New fields are only **appended** and the packet version is incremented. Readers ignore trailing bytes. Older peers can therefore read newer packets, and `Read(reader, version)` must understand all older versions.
- Invalid frames (too short, unknown id, version 0, limit exceeded) are discarded. After 20 invalid frames, the server closes the connection.

### Channels (`DeliveryChannel`)
| Channel | ENet Channel & Flags | Usage |
|---|---|---|
| `ReliableOrdered` | Channel 0 (`Reliable`) | Lobby, start, results, note events, voice control |
| `ReliableUnordered` | Channel 1 (`Reliable`) | Ping/Pong (dedicated channel, does not block lobby) |
| `Sequenced` | Channel 2 (`None` = unreliable sequenced) | Live scores, poses, download progress |
| `Voice` | Channel 3 (`None` = unreliable sequenced) | Voice chat Opus frames |

## 2. Flows

### Connection & Handshake
```
Client                          Server
  │── UDP Connect (Key) ───────►│
  │── Hello ───────────────────►│  check protocol version
  │◄─────────────────── Welcome │  PlayerId
  │── Ping ×8 (every 100 ms) ──►│  then every 2 s
  │◄──────────────────── Pong ×8│  → ClockSyncEstimator
```
- No `Hello` within 5 s → disconnect with `HandshakeRequired`.
- Wrong protocol version → disconnect with `IncompatibleProtocol`. The server reliably sends the `ErrorPacket` (`IsFatal = true`) before `DisconnectLater((uint)code)` and also passes the `ErrorCode` as ENet disconnect data.
- **Clock sync:** `offset = serverTime − (send + rtt/2)`. Window of 16 samples, faster half, median. Considered synchronized after 5 samples.

### Room & Lobby
```
POST /rooms ──► { code, hostKey, udpPort }
Client ── JoinRoom(code, hostKey) ──► Server ── RoomState ──► Client
                                         └── PlayerJoined ──► others
Host ── SelectLevel ──► Server ── SelectLevel + PlayerStateChanged(all reset) ──► all
Player ── SetPlayerState(ready, map) ──► Server ── PlayerStateChanged ──► all
```
- The host is whoever presents the `hostKey`, otherwise the first player. If the host leaves the room, the next player (in join order) becomes host.
- Custom rooms allow Ready in the lobby with a selection and `Ready` or `NeedsDownload` availability. Quick Play accepts readiness before picking a level. Missing mods or an unavailable map clear readiness. Cancelling an unsuccessful Quick Play start clears votes to start (song suggestions remain).
- Empty rooms are deleted after `EmptyRoomTimeoutSec` (120 s).

### Round (MVP, #1 Force Start, #2 Quick Return)
```
Host ── StartRequest(force) ──► Server: determine candidates
Server ── RoomCountdown(WaitingForMaps, now + 40 s) ──► all   (download missing maps)
  (all candidates Ready/Unavailable/MissingMods OR deadline) ─► RoomCountdown(Countdown, now + 5 s)
  (unready/leave locked, gong in lobby) ─► end ─► participants = candidates with map
Server ── LoadLevel(selection, participants, deadline) ──► all
Participant ── LevelLoaded(success) ──► Server
  (all loaded OR 30 s deadline) ─► Server ── LevelStart(startTime = now + 3500 ms) ──► all
  (clients show "READY! / SET! / GO!" during this time)
Participant ── ScoreUpdate (≈4 Hz) ──► Server ── PlayerScore ──► all others
Participant ── LevelFinished(result) ──► Server
  (all finished OR ResultsTimeoutSec after first result) ─► Server ── Results ──► all
  → room is back in the lobby, all ready flags reset (PlayerStateChanged)
```
- **Normal:** all players must be ready (otherwise `NotAllReady`).
- **Force (host start):** candidates = everyone without forbidden mods, ready or not. Anyone who does not have the map gets `MapWaitSec` (40 s) to download it; afterwards everyone with `MapAvailability.Ready` plays.
- During the lobby countdown, the server rejects "Unready" (`InvalidState`) and level changes. If all candidates leave the room, the start is cancelled (`RoomCountdown(None)`).
- Anyone who does not load in time or reports `Success = false` is dropped from the round. If nobody loads: `ErrorPacket(RoundCancelled)` + empty `Results`.
- While a player has a pending scene load, the load deadline takes precedence over the application heartbeat. A timeout sends `RoundCancelled` to the affected client. The remaining players can continue.
- Results reserve the ten wire slots for current players first. Remaining slots hold the most recent departed players, preserving submitted results or recording `DidNotFinish`.
- Identity in `LevelFinished` (PlayerId/Name) is **overwritten** by the server.
- Results sorting: `Cleared` before Failed/Quit, then score descending, then `DidNotFinish`.
- Safety net: a round ends at the latest after `MaxRoundDurationMin` (30 min).
- Anyone joining during a round sees the phase and `RoundStartTimeServerMs` in `RoomState`, but is not a participant until they send `JoinRound` (#6).

## 3. Packets

The "Max. Payload" column is an upper bound (all strings full, 3-byte UTF-8) and is verified by tests.

| Id | Packet | Direction | Channel |
|---|---|---|---|
| 1 | [`HelloPacket`](#hello) | Client → server | ReliableOrdered |
| 2 | [`WelcomePacket`](#welcome) | Server → client | ReliableOrdered |
| 3 | [`ErrorPacket`](#error) | Server → client | ReliableOrdered |
| 4 | [`PingPacket`](#ping) | Client → server | ReliableUnordered |
| 5 | [`PongPacket`](#pong) | Server → client | ReliableUnordered |
| 6 | [`ClientModsPacket`](#clientmods) | Client → server | ReliableOrdered |
| 7 | [`SetAvatarLookPacket`](#setavatarlook) | Client → server | ReliableOrdered |
| 20 | [`JoinRoomPacket`](#joinroom) | Client → server | ReliableOrdered |
| 21 | [`RoomStatePacket`](#roomstate) | Server → client | ReliableOrdered |
| 22 | [`PlayerJoinedPacket`](#playerjoined) | Server → clients | ReliableOrdered |
| 23 | [`PlayerLeftPacket`](#playerleft) | Server → clients | ReliableOrdered |
| 24 | [`LeaveRoomPacket`](#leaveroom) | Client → server | ReliableOrdered |
| 25 | [`SetPlayerStatePacket`](#setplayerstate) | Client → server | ReliableOrdered |
| 26 | [`PlayerStateChangedPacket`](#playerstatechanged) | Server → clients | ReliableOrdered |
| 27 | [`SelectLevelPacket`](#selectlevel) | Host → server (request), server → clients (confirmed) | ReliableOrdered |
| 28 | [`RoomSettingsPacket`](#roomsettings) | Host → server (request), server → clients (clamped, confirmed) | ReliableOrdered |
| 29 | [`KickPlayerPacket`](#kickplayer) | Host → server | ReliableOrdered |
| 30 | [`TransferHostPacket`](#transferhost) | Host → server | ReliableOrdered |
| 31 | [`HostChangedPacket`](#hostchanged) | Server → clients | ReliableOrdered |
| 32 | [`RoomRulesPacket`](#roomrules) | Host → server (request), server → clients (confirmed) | ReliableOrdered |
| 33 | [`SuggestPacket`](#suggest) | Client → server | ReliableOrdered |
| 34 | [`PlayerSuggestionPacket`](#playersuggestion) | Server → clients | ReliableOrdered |
| 35 | [`PlayerAvatarLookPacket`](#playeravatarlook) | Server → clients | ReliableOrdered |
| 36 | [`RerollCodePacket`](#rerollcode--roomcodechanged) | Host → server | ReliableOrdered |
| 37 | [`RoomCodeChangedPacket`](#rerollcode--roomcodechanged) | Server → clients | ReliableOrdered |
| 38 | [`RoomCountdownPacket`](#roomcountdown) | Server → clients | ReliableOrdered |
| 39 | [`PlayerPingsPacket`](#playerpings) | Server → clients | ReliableOrdered |
| 40 | [`PickerChangedPacket`](#pickerchanged) | Server → clients | ReliableOrdered |
| 41 | [`SetPlayerOptionsPacket`](#setplayeroptions--playeroptions) | Client → server | ReliableOrdered |
| 42 | [`PlayerOptionsPacket`](#setplayeroptions--playeroptions) | Server → clients | ReliableOrdered |
| 43 | [`MapProgressPacket`](#mapprogress--playermapprogress) | Client → server | Sequenced |
| 44 | [`PlayerMapProgressPacket`](#mapprogress--playermapprogress) | Server → clients | Sequenced |
| 45 | [`RequestMapSharePacket`](#map-sharing) | Client → server | ReliableOrdered |
| 46 | [`MapShareStatusPacket`](#map-sharing) | Server → client | ReliableOrdered |
| 47 | [`UploadMapSharePacket`](#map-sharing) | Server → client | ReliableOrdered |
| 48 | [`CancelStartPacket`](#cancelstart) | Host → server | ReliableOrdered |
| 71 | [`NoteEventsPacket`](#noteevents--playernoteevents) | Participant → server | ReliableOrdered |
| 72 | [`PlayerNoteEventsPacket`](#noteevents--playernoteevents) | Server → clients | ReliableOrdered |
| 73 | [`StopRoundPacket`](#stopround) | Host → server | ReliableOrdered |
| 60 | [`StartRequestPacket`](#startrequest) | Host → server | ReliableOrdered |
| 61 | [`LoadLevelPacket`](#loadlevel) | Server → clients | ReliableOrdered |
| 62 | [`LevelLoadedPacket`](#levelloaded) | Client → server | ReliableOrdered |
| 63 | [`LevelStartPacket`](#levelstart) | Server → clients | ReliableOrdered |
| 64 | [`ScoreUpdatePacket`](#scoreupdate) | Client → server | Sequenced |
| 65 | [`PlayerScorePacket`](#playerscore) | Server → clients | Sequenced |
| 66 | [`LevelFinishedPacket`](#levelfinished) | Client → server | ReliableOrdered |
| 67 | [`ResultsPacket`](#results) | Server → clients | ReliableOrdered |
| 68 | [`JoinRoundPacket`](#joinround) | Client → server | ReliableOrdered |
| 69 | [`PoseUpdatePacket`](#poseupdate) | Client → server | Sequenced |
| 70 | [`PlayerPosePacket`](#playerpose) | Server → clients | Sequenced |
| 90 | [`JoinVoiceChannelPacket`](#voice-chat) | Client → server | ReliableOrdered |
| 91 | [`LeaveVoiceChannelPacket`](#voice-chat) | Client → server | ReliableOrdered |
| 92 | [`VoiceChannelStatePacket`](#voice-chat) | Server → client | ReliableOrdered |
| 93 | [`VoicePeerJoinedPacket`](#voice-chat) | Server → clients | ReliableOrdered |
| 94 | [`VoicePeerLeftPacket`](#voice-chat) | Server → clients | ReliableOrdered |
| 95 | [`VoiceMuteStatePacket`](#voice-chat) | Client ↔ server | ReliableOrdered |
| 96 | [`VoiceAudioPacket`](#voice-chat) | Client ↔ server | Voice |

### Hello

**Id** 1 · **Version** 1 · **Direction** Client → server · **Channel** ReliableOrdered · **Class** `HelloPacket`

First packet after connecting: who the client is and what it can do.

| Field | Type | Description |
|---|---|---|
| `ProtocolVersion` | uint16 | Must equal `ProtocolInfo.ProtocolVersion` of the server. |
| `ModVersion` | string (≤ `MaxModVersionLength` chars) | Version of the sending mod or tool (e.g. "0.1.0"). |
| `UserId` | string (≤ `MaxUserIdLength` chars) | Platform user id (not verified in the MVP, see PLAN.md E7). **Empty while the client does not know it.** The server never replaces a session, gives host rights back or bans by user id on an empty id, nor on the shared placeholders `quest-player` / `quest-user` that Quest clients up to 0.1.0 sent (`UserIds.IsUnique`). |
| `UserName` | string (≤ `MaxPlayerNameLength` chars) | Display name. |
| `Platform` | `Platform` (byte) | Platform of `UserId`. |
| `Capabilities` | uint16 count + string[] (≤ MaxCapabilities, each ≤ MaxCapabilityLength) | Ids of enabled XC modules/features, e.g. "XC.Multiplayer". |

### Welcome

**Id** 2 · **Version** 1 · **Direction** Server → client · **Channel** ReliableOrdered · **Class** `WelcomePacket`

Handshake accepted. Carries the server-assigned player id.

| Field | Type | Description |
|---|---|---|
| `PlayerId` | int32 | Id of this connection; used in all room packets. |
| `ServerVersion` | string (≤ `MaxServerVersionLength` chars) | Server build version. |
| `ServerTimeMs` | int64 | Server time when sending. Only a first estimate; use Ping/Pong for real sync. |

### Error

**Id** 3 · **Version** 1 · **Direction** Server → client · **Channel** ReliableOrdered · **Class** `ErrorPacket`

Tells the client that a request failed or the connection will be closed.

| Field | Type | Description |
|---|---|---|
| `Code` | `ErrorCode` (uint16) | Machine readable reason. |
| `Message` | string (≤ `MaxMessageLength` chars) | English text for logs; clients show a localized text based on `Code`. |
| `IsFatal` | bool | True if the server closes the connection right after this packet. |

### Ping

**Id** 4 · **Version** 1 · **Direction** Client → server · **Channel** ReliableUnordered · **Class** `PingPacket`

Clock sync request (NTP-like). The server answers immediately with Pong.

| Field | Type | Description |
|---|---|---|
| `ClientTimeMs` | int64 | Client's local monotonic time when sending. |

### Pong

**Id** 5 · **Version** 1 · **Direction** Server → client · **Channel** ReliableUnordered · **Class** `PongPacket`

Clock sync answer.

| Field | Type | Description |
|---|---|---|
| `ClientTimeMs` | int64 | Echo of `PingPacket.ClientTimeMs`. |
| `ServerTimeMs` | int64 | Server time when answering. |

### JoinRoom

**Id** 20 · **Version** 1 · **Direction** Client → server · **Channel** ReliableOrdered · **Class** `JoinRoomPacket`

Join a room by its code. Rooms are created via REST (POST /rooms).

| Field | Type | Description |
|---|---|---|
| `RoomCode` | string (≤ `RoomCodeLength` chars) | Room code, case-insensitive. |
| `HostKey` | string (≤ `MaxHostKeyLength` chars) | Secret returned by POST /rooms. Whoever presents it becomes host. Empty for normal players. |

### RoomState

**Id** 21 · **Version** 6 (v6 appends selection requirements when present, v5: `VoiceToken` appended; v4: Settings Extras 2 and `PickerPlayerId` appended; v2: `ForbiddenModIds`, `RuleViolatorIds` appended; v3: Settings Extras, `Kind`, `Difficulties`, `CountdownEndServerMs` appended; older frames remain readable) · **Direction** Server → client · **Channel** ReliableOrdered · **Class** `RoomStatePacket`

Full snapshot of a room. Sent to a player right after joining.

| Field | Type | Description |
|---|---|---|
| `RoomCode` | string (≤ `RoomCodeLength` chars) | Room code. |
| `Phase` | `RoomPhase` (byte) | Current phase. |
| `HostPlayerId` | int32 | Player id of the host. |
| `Settings` | `RoomSettings` | Room settings. |
| `Selection` | bool + `LevelSelection` (optional) | Selected level, or null if the host has not picked one. |
| `Players` | uint16 count + `RoomPlayer`[] (≤ MaxPlayersPerRoom) | Everybody in the room, including the receiver. |
| `RoundStartTimeServerMs` | int64 | Start time of the running round (Playing phase), otherwise 0. Needed later for jump-in (#6) and lobby music (#4). |
| v2 `ForbiddenModIds`, `RuleViolatorIds` | lists | Room rules (#5). |
| v3 Settings Extras | bool `IsPublic` + byte `PlayerLayout` | See `RoomSettings`. |
| v3 `Kind` | `RoomKind` (byte) | `Custom` (host) or `QuickPlay` (server-managed, no host). |
| v3 `Difficulties` | `DifficultyMask` (byte) | Quick Play filter (Easy = 1 … Expert+ = 16, 31 = all). |
| v3 `StartStage` | `StartStage` (byte) | Start progress (see RoomCountdown). |
| v3 `CountdownEndServerMs` | int64 | End of the current start stage, otherwise 0. |
| v4 `PickerPlayerId` | int32 | Player ID currently allowed to pick the level. |
| v5 `VoiceToken` | string (≤ 48 chars) | Server-generated random token for the room's private voice channel (does not change on code reroll). |
| v6 `RequiredCapabilities` | uint16 count + up to 16 strings of 64 characters | Appended only when the room has a selection. |

### PlayerJoined

**Id** 22 · **Version** 1 · **Direction** Server → clients · **Channel** ReliableOrdered · **Class** `PlayerJoinedPacket`

A player joined the room.

| Field | Type | Description |
|---|---|---|
| `Player` | `RoomPlayer` | The new player. |

### PlayerLeft

**Id** 23 · **Version** 1 · **Direction** Server → clients · **Channel** ReliableOrdered · **Class** `PlayerLeftPacket`

A player left the room.

| Field | Type | Description |
|---|---|---|
| `PlayerId` | int32 | Who left. |
| `Reason` | `PlayerLeftReason` (byte) | Why. |

### LeaveRoom

**Id** 24 · **Version** 1 · **Direction** Client → server · **Channel** ReliableOrdered · **Class** `LeaveRoomPacket`

Leave the current room (the connection stays open).

_No fields._

### SetPlayerState

**Id** 25 · **Version** 1 · **Direction** Client → server · **Channel** ReliableOrdered · **Class** `SetPlayerStatePacket`

The client's wish for its own lobby state. The server may refuse ready (e.g. map missing).

| Field | Type | Description |
|---|---|---|
| `IsReady` | bool | Wants to be ready. |
| `MapAvailability` | `MapAvailability` (byte) | Local availability of the selected level. |

### PlayerStateChanged

**Id** 26 · **Version** 2 (v2: `ViolatesRules` appended) · **Direction** Server → clients · **Channel** ReliableOrdered · **Class** `PlayerStateChangedPacket`

Authoritative lobby state of one player.

| Field | Type | Description |
|---|---|---|
| `PlayerId` | int32 | Whose state changed. |
| `IsReady` | bool | Ready state. |
| `MapAvailability` | `MapAvailability` (byte) | Map availability. |

### SelectLevel

**Id** 27 · **Version** 2 · **Direction** Host → server (request), server → clients (confirmed) · **Channel** ReliableOrdered · **Class** `SelectLevelPacket`

Each selection resets availability, including identical picks. Custom rooms reset readiness. Quick Play preserves it until a player opts out or reports an unplayable level.

| Field | Type | Description |
|---|---|---|
| `Selection` | `LevelSelection` | The selected level. |
| v2 `RequiredCapabilities` | uint16 count + up to 16 strings of 64 characters | Required SongCore capabilities. |

### RoomSettings

**Id** 28 · **Version** 3 (v2: Settings Extras `IsPublic`, `Layout`; v3: Extras 2 appended) · **Direction** Host → server (request), server → clients (clamped, confirmed) · **Channel** ReliableOrdered · **Class** `RoomSettingsPacket`

Room settings change.

| Field | Type | Description |
|---|---|---|
| `Settings` | `RoomSettings` | New settings. |

### KickPlayer

**Id** 29 · **Version** 1 · **Direction** Host → server · **Channel** ReliableOrdered · **Class** `KickPlayerPacket`

Remove a player from the room.

| Field | Type | Description |
|---|---|---|
| `PlayerId` | int32 | Player to kick. |

### TransferHost

**Id** 30 · **Version** 1 · **Direction** Host → server · **Channel** ReliableOrdered · **Class** `TransferHostPacket`

Give host rights to another player.

| Field | Type | Description |
|---|---|---|
| `PlayerId` | int32 | New host. |

### HostChanged

**Id** 31 · **Version** 1 · **Direction** Server → clients · **Channel** ReliableOrdered · **Class** `HostChangedPacket`

The room has a new host.

| Field | Type | Description |
|---|---|---|
| `HostPlayerId` | int32 | New host. |

### StartRequest

**Id** 60 · **Version** 1 · **Direction** Host → server · **Channel** ReliableOrdered · **Class** `StartRequestPacket`

Start the round. Without force, every player must be ready.

| Field | Type | Description |
|---|---|---|
| `Force` | bool | Force start (#1): start with everybody who has the map, ready or not. |

### LoadLevel

**Id** 61 · **Version** 1 · **Direction** Server → clients · **Channel** ReliableOrdered · **Class** `LoadLevelPacket`

Load the level now. Players not in `ParticipantIds` stay in the lobby.

| Field | Type | Description |
|---|---|---|
| `Selection` | `LevelSelection` | Level and forced modifiers. |
| `ParticipantIds` | uint16 count + int32[] (≤ MaxPlayersPerRoom) | Players who take part in this round. |
| `LoadDeadlineServerMs` | int64 | Participants that have not reported LevelLoaded by then are dropped from the round. |
| `AllowScoreSubmission` | bool | Whether leaderboard mods may submit the score (E4). |

### LevelLoaded

**Id** 62 · **Version** 1 · **Direction** Client → server · **Channel** ReliableOrdered · **Class** `LevelLoadedPacket`

The client finished loading (or could not load) the level and waits for LevelStart.

| Field | Type | Description |
|---|---|---|
| `Success` | bool | False if loading failed; the player is dropped from the round. |

### LevelStart

**Id** 63 · **Version** 1 · **Direction** Server → clients · **Channel** ReliableOrdered · **Class** `LevelStartPacket`

The first packet synchronizes playback. A new room member joining mid-round receives the active roster immediately after `RoomState`. Subsequent roster updates keep the original timestamp and exclude pending loads and finished participants. Clients release the start gate only when their own ID is present. Against older servers, incoming live scores can identify active players until the roster arrives.

| Field | Type | Description |
|---|---|---|
| `StartTimeServerMs` | int64 | Server time at which song time 0 plays. |
| `ParticipantIds` | uint16 count + int32[] (≤ MaxPlayersPerRoom) | Players who actually play (loaded in time). |

### ScoreUpdate

**Id** 64 · **Version** 1 · **Direction** Client → server · **Channel** Sequenced · **Class** `ScoreUpdatePacket`

Live score of the sender (≈2–5 Hz).

| Field | Type | Description |
|---|---|---|
| `Score` | `ScoreSnapshot` | Current score. |

### PlayerScore

**Id** 65 · **Version** 1 · **Direction** Server → clients · **Channel** Sequenced · **Class** `PlayerScorePacket`

Live score of another player, relayed by the server.

| Field | Type | Description |
|---|---|---|
| `PlayerId` | int32 | Whose score. |
| `Score` | `ScoreSnapshot` | The score. |

### LevelFinished

**Id** 66 · **Version** 1 · **Direction** Client → server · **Channel** ReliableOrdered · **Class** `LevelFinishedPacket`

Final result of the sender. The server ignores PlayerId/PlayerName in it and fills them itself.

| Field | Type | Description |
|---|---|---|
| `Result` | `PlayerResult` | Final result. |

### Results

**Id** 67 · **Version** 1 · **Direction** Server → clients · **Channel** ReliableOrdered · **Class** `ResultsPacket`

Round results. When this arrives, the room is already back in the Lobby phase (#2).

| Field | Type | Description |
|---|---|---|
| `Results` | uint16 count + `PlayerResult`[] (≤ MaxPlayersPerRoom) | One entry per participant, best score first. |

### ClientMods

**Id** 6 · **Version** 1 · **Direction** Client → server · **Channel** ReliableOrdered · **Class** `ClientModsPacket`

IDs of enabled BSIPA plugins (≤ 200, each ≤ 48 chars). Sent after `Welcome`, before `JoinRoom`. A modified client can lie: this is fairness among friends, not anti-cheat (#5).

### RoomRules

**Id** 32 · **Version** 1 · **Direction** Host → server, server → clients · **Channel** ReliableOrdered · **Class** `RoomRulesPacket`

`ForbiddenModIds` (≤ 32, each ≤ 48 chars, case-insensitive). Host only, lobby only. The server sanitizes the list (trim, deduplicate), broadcasts it to everyone, and re-evaluates all players: rule violators lose "ready". `SetPlayerState(ready)` from a violator → `ErrorCode.ForbiddenMods` with the list of mods to disable. Force Start excludes violators.

### Suggest / PlayerSuggestion

**Id** 33 / 34 · **Version** 2 · **Channel** ReliableOrdered. When a level is present, v2 appends `RequiredCapabilities` after the complete v1 payload, using the same limits as `SelectLevel`. Older frames imply an empty list. `Suggestion` = optional `LevelSelection` + optional modifiers (`HasModifiers`, `ModifierFlags`, `SongSpeed`). Any player in the lobby may make one suggestion (replaces their previous one, empty = clear); the server broadcasts it as `PlayerSuggestion` to everyone (including the sender). Newly joined players receive existing suggestions after `RoomState`. After each round, the server clears all suggestions. Outside the lobby: `InvalidState`.

### SetAvatarLook / PlayerAvatarLook

**Id** 7 / 35 · **Version** 1 · **Channel** ReliableOrdered. `AvatarLook` = up to 4 entries (`uint` avatar system hash + bytes ≤ 1024) – the game's avatar data, opaque to XC. The client sends it after connecting and whenever it changes; the server stores it per connection, broadcasts it in the room, and exchanges it in both directions on join.

### RerollCode / RoomCodeChanged

**Id** 36 / 37 · **Version** 1 · **Channel** ReliableOrdered. The host requests a new room code (no payload); the server assigns a free code, the old code immediately stops working, and it broadcasts `RoomCodeChanged { RoomCode }` to everyone. Quick Play rooms have no host, so no reroll.

### RoomCountdown

**Id** 38 · **Version** 1 · **Channel** ReliableOrdered. `Stage` `StartStage` (byte: `None` 0, `WaitingForMaps` 1, `Countdown` 2) + `EndServerMs` int64 (deadline or start time, 0 for `None`). Applies to custom rooms (after *Start*) and Quick Play: Quick Play starts when everyone is ready or at least half the room has been ready for `QuickPlayPartialReadyWaitSec` (30 s); the server picks the most-voted suggestion (same level and difficulty, earliest tie-breaker; without modifiers), sends `SelectLevel` (if no suggestion: random song from the server's `SongPool`), and begins `WaitingForMaps` (candidates = ready players; anyone pressing Unready during this stage drops out).

### CancelStart

**Id** 48 · **Version** 1 · **Direction** Host → server · **Channel** ReliableOrdered · **Class** `CancelStartPacket`

The host cancels a running start sequence (`WaitingForMaps` or `Countdown`) in the lobby. The server resets `StartStage` back to `None` and broadcasts `RoomCountdown(None, 0)` to everyone. Outside the lobby or when no start is running: `InvalidState`; for non-hosts: `NotHost`.

_No fields._

### PickerChanged

**Id** 40 · **Version** 1. `PlayerId` int32: who currently picks the song (song selection modes). `RoomSettings.SongSelection` (`SongPickMode` byte): `HostPicks` 0 · `Vote` 1 (on *Start*, the most-voted suggestion wins; the host's choice counts as one vote, earliest wins ties) · `RoundRobin` 2 (after each round, the next player in join order) · `RandomPlayer` 3. Both the host and the current picker may send `SelectLevel`.

### SetPlayerOptions / PlayerOptions

**Id** 41 / 42 · **Version** 1. `PlayerOptions`: bool `HasDifficulty` + byte `Difficulty` + bool `HasModifiers` + uint32 `Modifiers` (excluding song speed). The client reports its own choice, and the server broadcasts it (including to newly joined players). Only takes effect when `RoomSettings.PerPlayerDifficulty`/`PerPlayerModifiers` is enabled; each client then starts the level with its own choice, and spectators use their target's choice. A participant who exited the level with `Quit` may rejoin via `JoinRound`.

### MapProgress / PlayerMapProgress

**Id** 43 / 44 · **Version** 1 · **Channel** Sequenced. `Percent` byte (0–100, clamped by server). When downloading a missing map, the client reports progress in 5% steps; the server relays it with `PlayerId` to others (player list: "⬇ 45%").

### Map Sharing

For maps not available on BeatSaver (idea from BeatUpRcelyte, implemented over HTTP):
```
Client ── RequestMapShare(hash) ──► Server   (only the hash of the room's current selection)
  Server already has it ──► MapShareStatus(hash, true)
  otherwise ── UploadMapShare(hash, one-time token) ──► a player with MapAvailability Ready
               Player ── PUT /maps/{hash}?token=… (zip, ≤ MaxSharedMapMb) ──► Server
  Server ── MapShareStatus(hash, true) ──► all waiting clients   (false: nobody has it / upload timeout)
Client ── GET /maps/{hash} ──► verify zip (flat, only .dat/.json/.egg/.ogg/.wav/.png/.jpg, ≤ 150 MB uncompressed,
          requirements only Chroma/Noodle/Mapping Extensions) ─► extract to CustomLevels/XC shared <hash>
```
The server never opens the archives; it keeps them for at most `SharedMapLifetimeMin` (60 min) and up to `SharedMapCacheMb` (300 MB) total.

### NoteEvents / PlayerNoteEvents

**Id** 71 / 72 · **Version** 1 · **Channel** ReliableOrdered. Up to 64 `NoteEvent` per packet, about 10 packets/s: float `NoteTimeSec` (time of the note in the map) · byte `LineIndex` · byte `LineLayer` · byte `Color` (0 left, 1 right, 255 bomb) · byte `Result` (`GoodCut`, `BadCut`, `Miss`, `BombHit`) · uint16 `Score` (currently 0). Sent only by active participants in gameplay; the server relays them to all others. Spectators play the map locally in sync and dissolve the matching note on a hit (live replay, #3 Stage B); other players' lanes light up per note. Foundation for future replays.

### PlayerPings

**Id** 39 · **Version** 1 · **Channel** ReliableOrdered. Every 2 s per room: uint16 count (≤ MaxPlayersPerRoom) + for each, int32 `PlayerId` and uint16 round-trip time in ms (measured by the server, ENet `Peer.RoundTripTime`, capped at 65535). Displayed in the player list.

### JoinRound

**Id** 68 · **Version** 1 · **Direction** Client → server · **Channel** ReliableOrdered · **Class** `JoinRoundPacket`

A room member may request Jump-In while the round is playing, including after quitting. The server checks forbidden mods, map availability and outstanding loads. Legacy `Unknown` availability is accepted. A private `LoadLevel` disables score submission. A successful load adds the player to the active roster. The server sends `LevelStart` with the unchanged song start time to everyone except other pending joiners. A failed or expired load receives a targeted `RoundCancelled`. A player can retry while the round is still running.

_No fields._

### StopRound

**Id** 73 · **Version** 1 · **Direction** Host → server · **Channel** ReliableOrdered · **Class** `StopRoundPacket`

The host immediately ends a loading (`Loading`) or running (`Playing`) round for all players (e.g. if the host returned to the lobby early). The server concludes the round, sends `ResultsPacket` (in `Playing` with results reported so far and `DidNotFinish` for still-running participants; empty in `Loading`), and returns the room to `RoomPhase.Lobby`. Running clients automatically return to the lobby. In `RoomPhase.Lobby`: `InvalidState`; for non-hosts: `NotHost`.

_No fields._

### PoseUpdate / PlayerPose

**Id** 69 / 70 · **Version** 1 · **Channel** Sequenced · Classes `PoseUpdatePacket` (Client → server: `Pose`), `PlayerPosePacket` (Server → all others: `PlayerId` + `Pose`).

Head and hands (avatars, Phase 5), default 30 Hz (`PoseSendRateHz`). The server relays in every phase, but checks `PlayerPose.IsValid()` (positions ≤ 50 m, rotations approximately unit quaternions) and silently drops invalid data.

### Voice Chat

**Ids** 90–96 · **Version** 1 · Usable independently of multiplayer rooms (standalone lobby code, multiplayer-only, or auto-switch via `IXcRoomContext`).

- **`JoinVoiceChannel` (90, C → S, ReliableOrdered):** `ChannelKey` (32 bytes SHA-256 via `VoiceChannelKey.FromLobbyCode` with domain `"xc-voice-v1:"` or `FromRoomToken` with domain `"xc-voice-room-v1:"`), `DisplayName` (≤ 32 chars), `IsMuted` (bool). If the channel is full, the server replies with `ErrorCode.RoomFull`.
- **`LeaveVoiceChannel` (91, C → S, ReliableOrdered):** No fields; leaves the current voice channel (connection stays open).
- **`VoiceChannelState` (92, S → C, ReliableOrdered):** `Peers` (`uint16` count ≤ 32 + `VoicePeer[]`) – snapshot immediately after joining.
- **`VoicePeerJoined` (93, S → C, ReliableOrdered):** `Peer` (`VoicePeer`) – sent to existing members.
- **`VoicePeerLeft` (94, S → C, ReliableOrdered):** `PeerId` (`int32`).
- **`VoiceMuteState` (95, C ↔ S, ReliableOrdered):** `PeerId` (`int32`, overwritten by server), `IsMuted` (bool).
- **`VoiceAudio` (96, C ↔ S, channel `Voice` = ENet channel 3 unreliable sequenced):** `SenderId` (`int32`, overwritten by server), `Sequence` (`uint16`), `OpusFrame` (`uint16` length + bytes, max. 512 bytes, 48 kHz mono 20 ms Opus). Dedicated rate limiter on the server (`VoicePacketsPerSecond = 65`, `VoicePacketBurst = 130`) so 50 Hz audio never throttles lobby/gameplay packets.

*Coexistence:* If a client advertises the `"XC.Voice"` capability in `HelloPacket` without `"XC.Multiplayer"`, the server treats the connection as a voice-only session (`IsVoiceOnly`), which does not displace a multiplayer session sharing the same `UserId`.

## 4. Models (`XC.Protocol.Models`)

| Model | Fields |
|---|---|
| `PlayerInfo` | `PlayerId` int32 · `UserId` string ≤ 64 (cleared by the server before sending to other clients) · `Name` string ≤ 32 · `Platform` byte |
| `RoomPlayer` | `Info` PlayerInfo · `IsReady` bool · `MapAvailability` byte |
| `LevelRef` | `LevelId` string ≤ 128 (`custom_level_<40-Hex-SHA1>` for custom maps) · `Characteristic` string ≤ 32 · `Difficulty` byte |
| `LevelSelection` | `Level` LevelRef · `SongName`/`SongAuthor`/`Mapper` string ≤ 96 · `Modifiers` uint32 (flags) · `SongSpeed` byte · v2 (`SelectLevel` v2 / `RoomState` v6): `RequiredCapabilities` uint16 count (≤ 16) + string[] (≤ 64 chars, SongCore requirements such as `Chroma`, `Noodle Extensions`, `Mapping Extensions`, `Vivify`) |
| `Suggestion` | `Level` (bool + `LevelSelection`) · `HasModifiers` bool · `Modifiers` uint32 · `SongSpeed` byte |
| `PlayerOptions` | `HasDifficulty` bool · `Difficulty` byte · `HasModifiers` bool · `Modifiers` uint32 |
| `AvatarLook` | uint16 count (≤ 4) + for each, `uint32` TypeHash + bytes (uint16 length, ≤ 1024) |
| `PlayerPose` | `Head`, `LeftHand`, `RightHand`: each `float[7]` = position xyz + rotation xyzw (meters, Unity axes, in the player's own playspace), 84 bytes |
| `NoteEvent` | `NoteTimeSec` float · `LineIndex` byte · `LineLayer` byte · `Color` byte · `Result` byte · `Score` int16 |
| `RoomSettings` | Base: `MaxPlayers` byte (2–10, never below current player count) · `ResultsTimeoutSec` uint16 (0–120, default 10) · `AllowScoreSubmission` bool (E4). Extras (v2): `IsPublic` bool · `Layout` `PlayerLayout` byte (`Lanes` = 0, `Gallery` = 1, `Front` = 2). Extras 2 (v3 / `RoomState` v4): `CountdownSec` byte (0–30, default = server option `StartCountdownSec`) · `SkipResults` bool · `SongSelection` byte · `PerPlayerDifficulty` bool · `PerPlayerModifiers` bool |
| `ScoreSnapshot` | `Score` int32 · `AccuracyBasisPoints` uint16 (10000 = 100%) · `Combo` int32 · `Misses` int32 · `SongTimeMs` int32 · `EnergyPercent` byte (0–100) |
| `PlayerResult` | `PlayerId` int32 · `PlayerName` string ≤ 32 · `EndReason` byte · `Score` int32 · `AccuracyBasisPoints` uint16 · `Misses` int32 · `MaxCombo` int32 |
| `VoicePeer` | `PeerId` int32 · `DisplayName` string ≤ 32 · `IsMuted` bool |
| `VoiceChannelKey` | Helper class (not a wire model): SHA-256 derivation (32 bytes) from lobby code (`"xc-voice-v1:"`) or room voice token (`"xc-voice-room-v1:"`) |

**Enums:** `Platform` (Unknown, Steam, Oculus) · `RoomKind` (Custom, QuickPlay) · `RoomPhase` (Lobby, Loading, Playing) · `StartStage` (None, WaitingForMaps, Countdown) · `PlayerLayout` (Lanes, Gallery, Front) · `SongPickMode` (HostPicks, Vote, RoundRobin, RandomPlayer) · `MapAvailability` (Unknown, Downloading, Ready, Unavailable, MissingMods, NeedsDownload) · `Difficulty` (Easy…ExpertPlus) · `DifficultyMask` (Flags: Easy…ExpertPlus, All) · `SongSpeed` (Normal, Faster, Slower, SuperFast) · `LevelEndReason` (Cleared, Failed, Quit, DidNotFinish) · `NoteResult` (GoodCut, BadCut, Miss, BombHit) · `PlayerLeftReason` (Left, Kicked, Disconnected) · `ModifierFlags` (NoFail, InstaFail, BatteryEnergy, NoBombs, NoWalls, NoArrows, GhostNotes, DisappearingArrows, SmallNotes, ProMode, StrictAngles, ZenMode).

### ErrorCode
| Value | Name | Description |
|---|---|---|
| 0 | Unknown | Unspecified (see text) |
| 1 | IncompatibleProtocol | Protocol version mismatch (fatal) |
| 2 | HandshakeRequired | First packet must be Hello / timeout (fatal) |
| 3 | InvalidPacket | Invalid packet |
| 4 | RateLimited | Too many packets (120/s, burst 240), packets dropped |
| 5 | ServerFull | No capacity |
| 10 | RoomNotFound | Unknown room code |
| 11 | RoomFull | Room is full |
| 12 | NotHost | Only the host may do this |
| 13 | NotInRoom | Requires being in a room |
| 14 | AlreadyInRoom | Already in a room |
| 15 | InvalidState | Not allowed in this room phase |
| 16 | MapNotReady | Ready requested without locally available map |
| 17 | NotAllReady | Start without Force, but not everyone is ready |
| 18 | PlayerNotFound | Target player not in the room |
| 19 | Kicked | Removed by the host |
| 20 | NoLevelSelected | No level selected |
| 21 | RoundCancelled | Nobody was able to load, round cancelled |
| 22 | ForbiddenMods | Ready rejected: forbidden mods enabled (#5) |
| 23 | Replaced | The same user reconnected; this older connection was closed (they regain host rights if they rejoin within 60 s) |

**Congestion protection:** If a connection's reliable queue backs up (> 32 packets), the server drops `Sequenced` packets (poses, live scores) for it until it clears again.

## 5. REST

| Method | Path | Response |
|---|---|---|
| `GET` | `/status` | `200 { name, version, protocolVersion, udpPort, rooms, players }` |
| `POST` | `/rooms` | `201 { code, hostKey, udpPort }` · `503` server full · `429` more than 10/min per IP |
| `GET` | `/rooms/{code}` | `200 { code, playerCount, maxPlayers, phase, songName, name, kind, difficulties }` · `404` |
| `PUT` | `/maps/{hash}?token=…` | Map sharing: upload from the requested player (`204`, `400` invalid token/hash, `413` too large, `429` rate limit); token is verified before reading the body |
| `GET` | `/maps/{hash}` | Map sharing: download zip (`404` if not present or invalid hash, `429` rate limit) |
| `GET` | `/rooms` | `200 [ … ]` public rooms with players (same fields) for the server browser |
| `POST` | `/quickplay?difficulties=<mask>` | `200 { code, udpPort }`: open Quick Play room with this exact filter, otherwise newly created · `503` · `429` |

`hostKey` is secret and intended only for the creator. `GET /rooms/{code}` intentionally does **not** expose user IDs.
