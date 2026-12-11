# XC-Protokoll

> Quelle der Wahrheit ist der Code in `src/XC.Protocol/`. Diese Datei beschreibt ihn für Menschen und KIs.
> **Protokollversion:** `ProtocolInfo.ProtocolVersion = 1` · **Stand:** 0.1.0

## 1. Transport

| | |
|---|---|
| REST | HTTP(S), JSON. Läuft hinter dem Reverse-Proxy (Standard-Port intern `5180`) |
| Echtzeit | UDP über **ENet** (`ENet-CSharp` 2.4.8 auf PC/Server + `third_party/enet/enet.h` für Quest C++), Standard-Port `7650` |
| Verbindungsschlüssel | `ProtocolInfo.EnetConnectionMagic = 0x58435031` (`"XCP1"`, 32-Bit ENet-Connect-Data, filtert fremden UDP-Verkehr) |
| Max. Paketgröße | 32768 Bytes inkl. Header (ENet fragmentiert zuverlässige Pakete automatisch; nötig für `ClientMods`) |
| Zeit | Serverzeit = Unix-Zeit in **ms** beim Serverstart + monotone Stoppuhr (`long`) |

### Frame-Format
```
ushort PacketId · byte PacketVersion · Payload…
```
- Alles **Little Endian**. Strings: `uint16` Byte-Länge + UTF-8 (Limits in Zeichen, geprüft beim Lesen und Schreiben).
- Bool = 1 Byte (0/1, alles andere ist ungültig). Enums = 1 Byte, nur definierte Werte erlaubt (Ausnahme: `ErrorCode` und `ModifierFlags`, die unbekannte Werte durchlassen, damit neuere Server/Clients neue Werte ergänzen können).
- **Versionierung:** Neue Felder werden nur **angehängt** und die Paketversion erhöht. Leser ignorieren überschüssige Bytes. Ältere Peers können neuere Pakete also lesen, und `Read(reader, version)` muss alle älteren Versionen verstehen.
- Ungültige Frames (zu kurz, unbekannte Id, Version 0, Limit verletzt) werden verworfen. Nach 20 ungültigen Frames trennt der Server die Verbindung.

### Kanäle (`DeliveryChannel`)
| Kanal | ENet-Kanal & Flags | Verwendung |
|---|---|---|
| `ReliableOrdered` | Kanal 0 (`Reliable`) | Lobby, Start, Ergebnisse, Noten-Ereignisse, Voice-Control |
| `ReliableUnordered` | Kanal 1 (`Reliable`) | Ping/Pong (eigenständiger Kanal, blockiert Lobby nicht) |
| `Sequenced` | Kanal 2 (`None` = unreliable sequenced) | Live-Scores, Posen, Download-Fortschritt |
| `Voice` | Kanal 3 (`None` = unreliable sequenced) | Voice-Chat-Opus-Frames |

## 2. Abläufe

### Verbindung & Handshake
```
Client                          Server
  │── UDP Connect (Key) ───────►│
  │── Hello ───────────────────►│  Protokollversion prüfen
  │◄─────────────────── Welcome │  PlayerId
  │── Ping ×8 (alle 100 ms) ───►│  danach alle 2 s
  │◄──────────────────── Pong ×8│  → ClockSyncEstimator
```
- Kein `Hello` innerhalb von 5 s → Trennung mit `HandshakeRequired`.
- Falsche Protokollversion → Trennung mit `IncompatibleProtocol`. Der Server sendet das `ErrorPacket` (`IsFatal = true`) zuverlässig vor `DisconnectLater((uint)code)` und übergibt den `ErrorCode` zusätzlich als ENet-Disconnect-Data.
- **Zeit-Sync:** `offset = serverTime − (send + rtt/2)`. Fenster von 16 Messungen, davon die schnellere Hälfte, Median. Gilt nach 5 Messungen als synchron.

### Raum & Lobby
```
POST /rooms ──► { code, hostKey, udpPort }
Client ── JoinRoom(code, hostKey) ──► Server ── RoomState ──► Client
                                         └── PlayerJoined ──► andere
Host ── SelectLevel ──► Server ── SelectLevel + PlayerStateChanged(alle zurückgesetzt) ──► alle
Spieler ── SetPlayerState(ready, map) ──► Server ── PlayerStateChanged ──► alle
```
- Host ist, wer den `hostKey` vorlegt, sonst der erste Spieler. Verlässt der Host den Raum, wird der nächste (Beitrittsreihenfolge) Host.
- Ready ist nur in der Lobby, mit gewähltem Level und `MapAvailability.Ready` möglich. Abgelehnte Ready-Wünsche übernehmen trotzdem die Map-Verfügbarkeit.
- Leere Räume werden nach `EmptyRoomTimeoutSec` (120 s) gelöscht.

### Runde (MVP, #1 Force Start, #2 Schnell zurück)
```
Host ── StartRequest(force) ──► Server: Kandidaten bestimmen
Server ── RoomCountdown(WaitingForMaps, jetzt + 40 s) ──► alle   (fehlende Maps laden)
  (alle Kandidaten Ready/Unavailable ODER Frist) ─► RoomCountdown(Countdown, jetzt + 5 s)
  (Unready/Verlassen gesperrt, Gong in der Lobby) ─► Ende ─► Teilnehmer = Kandidaten mit Map
Server ── LoadLevel(selection, teilnehmer, deadline) ──► alle
Teilnehmer ── LevelLoaded(success) ──► Server
  (alle geladen ODER Deadline 15 s) ─► Server ── LevelStart(startTime = jetzt + 3500 ms) ──► alle
  (Clients zeigen in dieser Zeit „READY! / SET! / GO!")
Teilnehmer ── ScoreUpdate (≈4 Hz) ──► Server ── PlayerScore ──► alle anderen
Teilnehmer ── LevelFinished(result) ──► Server
  (alle fertig ODER ResultsTimeoutSec nach dem ersten Ergebnis) ─► Server ── Results ──► alle
  → Raum ist wieder in der Lobby, alle Ready-Flags zurückgesetzt (PlayerStateChanged)
```
- **Normal:** alle Spieler müssen ready sein (sonst `NotAllReady`).
- **Force (Start des Hosts):** Kandidaten = alle ohne verbotene Mods, egal ob ready. Wer die Map nicht hat, bekommt `MapWaitSec` (40 s) zum Laden; danach spielen alle mit `MapAvailability.Ready`.
- Während des Lobby-Countdowns lehnt der Server „Unready" (`InvalidState`) und Level-Wechsel ab. Verlassen alle Kandidaten den Raum, wird der Start abgebrochen (`RoomCountdown(None)`).
- Wer nicht rechtzeitig lädt oder `Success = false` meldet, fliegt aus der Runde. Lädt niemand: `ErrorPacket(RoundCancelled)` + leeres `Results`.
- Trennung während des Spiels: Spieler bleibt als `DidNotFinish` in den Ergebnissen.
- Identität in `LevelFinished` (PlayerId/Name) wird vom Server **überschrieben**.
- Sortierung der Ergebnisse: `Cleared` vor Failed/Quit, dann Score absteigend, dann `DidNotFinish`.
- Sicherheitsnetz: Runde endet spätestens nach `MaxRoundDurationMin` (30 min).
- Wer während einer Runde beitritt, sieht im `RoomState` Phase und `RoundStartTimeServerMs`, ist aber kein Teilnehmer, bis er `JoinRound` schickt (#6).

## 3. Pakete

Die Spalte „Max. Payload" ist eine obere Schranke (alle Strings voll, 3-Byte-UTF-8) und wird per Test geprüft.

| Id | Paket | Richtung | Kanal |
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
| 45 | [`RequestMapSharePacket`](#map-weitergabe) | Client → server | ReliableOrdered |
| 46 | [`MapShareStatusPacket`](#map-weitergabe) | Server → client | ReliableOrdered |
| 47 | [`UploadMapSharePacket`](#map-weitergabe) | Server → client | ReliableOrdered |
| 48 | [`CancelStartPacket`](#cancelstart) | Host → server | ReliableOrdered |
| 71 | [`NoteEventsPacket`](#noteevents--playernoteevents) | Teilnehmer → server | ReliableOrdered |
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

**Id** 1 · **Version** 1 · **Richtung** Client → server · **Kanal** ReliableOrdered · **Klasse** `HelloPacket`

First packet after connecting: who the client is and what it can do.

| Feld | Typ | Bedeutung |
|---|---|---|
| `ProtocolVersion` | uint16 | Must equal `ProtocolInfo.ProtocolVersion` of the server. |
| `ModVersion` | string (≤ `MaxModVersionLength` Zeichen) | Version of the sending mod or tool (e.g. "0.1.0"). |
| `UserId` | string (≤ `MaxUserIdLength` Zeichen) | Platform user id (not verified in the MVP, see PLAN.md E7). |
| `UserName` | string (≤ `MaxPlayerNameLength` Zeichen) | Display name. |
| `Platform` | `Platform` (byte) | Platform of `UserId`. |
| `Capabilities` | uint16 Anzahl + string[] (≤ MaxCapabilities, je ≤ MaxCapabilityLength) | Ids of enabled XC modules/features, e.g. "XC.Multiplayer". |

### Welcome

**Id** 2 · **Version** 1 · **Richtung** Server → client · **Kanal** ReliableOrdered · **Klasse** `WelcomePacket`

Handshake accepted. Carries the server-assigned player id.

| Feld | Typ | Bedeutung |
|---|---|---|
| `PlayerId` | int32 | Id of this connection; used in all room packets. |
| `ServerVersion` | string (≤ `MaxServerVersionLength` Zeichen) | Server build version. |
| `ServerTimeMs` | int64 | Server time when sending. Only a first estimate; use Ping/Pong for real sync. |

### Error

**Id** 3 · **Version** 1 · **Richtung** Server → client · **Kanal** ReliableOrdered · **Klasse** `ErrorPacket`

Tells the client that a request failed or the connection will be closed.

| Feld | Typ | Bedeutung |
|---|---|---|
| `Code` | `ErrorCode` (uint16) | Machine readable reason. |
| `Message` | string (≤ `MaxMessageLength` Zeichen) | English text for logs; clients show a localized text based on `Code`. |
| `IsFatal` | bool | True if the server closes the connection right after this packet. |

### Ping

**Id** 4 · **Version** 1 · **Richtung** Client → server · **Kanal** ReliableUnordered · **Klasse** `PingPacket`

Clock sync request (NTP-like). The server answers immediately with Pong.

| Feld | Typ | Bedeutung |
|---|---|---|
| `ClientTimeMs` | int64 | Client's local monotonic time when sending. |

### Pong

**Id** 5 · **Version** 1 · **Richtung** Server → client · **Kanal** ReliableUnordered · **Klasse** `PongPacket`

Clock sync answer.

| Feld | Typ | Bedeutung |
|---|---|---|
| `ClientTimeMs` | int64 | Echo of `PingPacket.ClientTimeMs`. |
| `ServerTimeMs` | int64 | Server time when answering. |

### JoinRoom

**Id** 20 · **Version** 1 · **Richtung** Client → server · **Kanal** ReliableOrdered · **Klasse** `JoinRoomPacket`

Join a room by its code. Rooms are created via REST (POST /rooms).

| Feld | Typ | Bedeutung |
|---|---|---|
| `RoomCode` | string (≤ `RoomCodeLength` Zeichen) | Room code, case-insensitive. |
| `HostKey` | string (≤ `MaxHostKeyLength` Zeichen) | Secret returned by POST /rooms. Whoever presents it becomes host. Empty for normal players. |

### RoomState

**Id** 21 · **Version** 5 (v5: `VoiceToken` angehängt; v4: Settings-Extras 2 und `PickerPlayerId` angehängt; v2: `ForbiddenModIds`, `RuleViolatorIds` angehängt; v3: Settings-Extras, `Kind`, `Difficulties`, `CountdownEndServerMs` angehängt; ältere Frames werden weiterhin gelesen) · **Richtung** Server → client · **Kanal** ReliableOrdered · **Klasse** `RoomStatePacket`

Full snapshot of a room. Sent to a player right after joining.

| Feld | Typ | Bedeutung |
|---|---|---|
| `RoomCode` | string (≤ `RoomCodeLength` Zeichen) | Room code. |
| `Phase` | `RoomPhase` (byte) | Current phase. |
| `HostPlayerId` | int32 | Player id of the host. |
| `Settings` | `RoomSettings` | Room settings. |
| `Selection` | bool + `LevelSelection` (optional) | Selected level, or null if the host has not picked one. |
| `Players` | uint16 Anzahl + `RoomPlayer`[] (≤ MaxPlayersPerRoom) | Everybody in the room, including the receiver. |
| `RoundStartTimeServerMs` | int64 | Start time of the running round (Playing phase), otherwise 0. Needed later for jump-in (#6) and lobby music (#4). |
| v2 `ForbiddenModIds`, `RuleViolatorIds` | Listen | Raum-Regeln (#5). |
| v3 Settings-Extras | bool `IsPublic` + byte `PlayerLayout` | siehe `RoomSettings`. |
| v3 `Kind` | `RoomKind` (byte) | `Custom` (Host) oder `QuickPlay` (serverseitig, kein Host). |
| v3 `Difficulties` | `DifficultyMask` (byte) | Quick-Play-Filter (Easy = 1 … Expert+ = 16, 31 = alle). |
| v3 `StartStage` | `StartStage` (byte) | Start-Fortschritt (siehe RoomCountdown). |
| v3 `CountdownEndServerMs` | int64 | Ende der aktuellen Start-Stufe, sonst 0. |
| v4 `PickerPlayerId` | int32 | Spieler-ID, die aktuell das Level wählen darf. |
| v5 `VoiceToken` | string (≤ 48 Zeichen) | Serverseitiger Zufalls-Token für den privaten Voice-Channel des Raums (ändert sich beim Code-Reroll nicht). |

### PlayerJoined

**Id** 22 · **Version** 1 · **Richtung** Server → clients · **Kanal** ReliableOrdered · **Klasse** `PlayerJoinedPacket`

A player joined the room.

| Feld | Typ | Bedeutung |
|---|---|---|
| `Player` | `RoomPlayer` | The new player. |

### PlayerLeft

**Id** 23 · **Version** 1 · **Richtung** Server → clients · **Kanal** ReliableOrdered · **Klasse** `PlayerLeftPacket`

A player left the room.

| Feld | Typ | Bedeutung |
|---|---|---|
| `PlayerId` | int32 | Who left. |
| `Reason` | `PlayerLeftReason` (byte) | Why. |

### LeaveRoom

**Id** 24 · **Version** 1 · **Richtung** Client → server · **Kanal** ReliableOrdered · **Klasse** `LeaveRoomPacket`

Leave the current room (the connection stays open).

_Keine Felder._

### SetPlayerState

**Id** 25 · **Version** 1 · **Richtung** Client → server · **Kanal** ReliableOrdered · **Klasse** `SetPlayerStatePacket`

The client's wish for its own lobby state. The server may refuse ready (e.g. map missing).

| Feld | Typ | Bedeutung |
|---|---|---|
| `IsReady` | bool | Wants to be ready. |
| `MapAvailability` | `MapAvailability` (byte) | Local availability of the selected level. |

### PlayerStateChanged

**Id** 26 · **Version** 2 (v2: `ViolatesRules` angehängt) · **Richtung** Server → clients · **Kanal** ReliableOrdered · **Klasse** `PlayerStateChangedPacket`

Authoritative lobby state of one player.

| Feld | Typ | Bedeutung |
|---|---|---|
| `PlayerId` | int32 | Whose state changed. |
| `IsReady` | bool | Ready state. |
| `MapAvailability` | `MapAvailability` (byte) | Map availability. |

### SelectLevel

**Id** 27 · **Version** 1 · **Richtung** Host → server (request), server → clients (confirmed) · **Kanal** ReliableOrdered · **Klasse** `SelectLevelPacket`

Level selection. Resets everybody's ready state and map availability.

| Feld | Typ | Bedeutung |
|---|---|---|
| `Selection` | `LevelSelection` | The selected level. |

### RoomSettings

**Id** 28 · **Version** 3 (v2: Settings-Extras `IsPublic`, `Layout`; v3: Extras 2 angehängt) · **Richtung** Host → server (request), server → clients (clamped, confirmed) · **Kanal** ReliableOrdered · **Klasse** `RoomSettingsPacket`

Room settings change.

| Feld | Typ | Bedeutung |
|---|---|---|
| `Settings` | `RoomSettings` | New settings. |

### KickPlayer

**Id** 29 · **Version** 1 · **Richtung** Host → server · **Kanal** ReliableOrdered · **Klasse** `KickPlayerPacket`

Remove a player from the room.

| Feld | Typ | Bedeutung |
|---|---|---|
| `PlayerId` | int32 | Player to kick. |

### TransferHost

**Id** 30 · **Version** 1 · **Richtung** Host → server · **Kanal** ReliableOrdered · **Klasse** `TransferHostPacket`

Give host rights to another player.

| Feld | Typ | Bedeutung |
|---|---|---|
| `PlayerId` | int32 | New host. |

### HostChanged

**Id** 31 · **Version** 1 · **Richtung** Server → clients · **Kanal** ReliableOrdered · **Klasse** `HostChangedPacket`

The room has a new host.

| Feld | Typ | Bedeutung |
|---|---|---|
| `HostPlayerId` | int32 | New host. |

### StartRequest

**Id** 60 · **Version** 1 · **Richtung** Host → server · **Kanal** ReliableOrdered · **Klasse** `StartRequestPacket`

Start the round. Without force, every player must be ready.

| Feld | Typ | Bedeutung |
|---|---|---|
| `Force` | bool | Force start (#1): start with everybody who has the map, ready or not. |

### LoadLevel

**Id** 61 · **Version** 1 · **Richtung** Server → clients · **Kanal** ReliableOrdered · **Klasse** `LoadLevelPacket`

Load the level now. Players not in `ParticipantIds` stay in the lobby.

| Feld | Typ | Bedeutung |
|---|---|---|
| `Selection` | `LevelSelection` | Level and forced modifiers. |
| `ParticipantIds` | uint16 Anzahl + int32[] (≤ MaxPlayersPerRoom) | Players who take part in this round. |
| `LoadDeadlineServerMs` | int64 | Participants that have not reported LevelLoaded by then are dropped from the round. |
| `AllowScoreSubmission` | bool | Whether leaderboard mods may submit the score (E4). |

### LevelLoaded

**Id** 62 · **Version** 1 · **Richtung** Client → server · **Kanal** ReliableOrdered · **Klasse** `LevelLoadedPacket`

The client finished loading (or could not load) the level and waits for LevelStart.

| Feld | Typ | Bedeutung |
|---|---|---|
| `Success` | bool | False if loading failed; the player is dropped from the round. |

### LevelStart

**Id** 63 · **Version** 1 · **Richtung** Server → clients · **Kanal** ReliableOrdered · **Klasse** `LevelStartPacket`

Synchronized start. Every participant starts the song at exactly this server time.

| Feld | Typ | Bedeutung |
|---|---|---|
| `StartTimeServerMs` | int64 | Server time at which song time 0 plays. |
| `ParticipantIds` | uint16 Anzahl + int32[] (≤ MaxPlayersPerRoom) | Players who actually play (loaded in time). |

### ScoreUpdate

**Id** 64 · **Version** 1 · **Richtung** Client → server · **Kanal** Sequenced · **Klasse** `ScoreUpdatePacket`

Live score of the sender (≈2–5 Hz).

| Feld | Typ | Bedeutung |
|---|---|---|
| `Score` | `ScoreSnapshot` | Current score. |

### PlayerScore

**Id** 65 · **Version** 1 · **Richtung** Server → clients · **Kanal** Sequenced · **Klasse** `PlayerScorePacket`

Live score of another player, relayed by the server.

| Feld | Typ | Bedeutung |
|---|---|---|
| `PlayerId` | int32 | Whose score. |
| `Score` | `ScoreSnapshot` | The score. |

### LevelFinished

**Id** 66 · **Version** 1 · **Richtung** Client → server · **Kanal** ReliableOrdered · **Klasse** `LevelFinishedPacket`

Final result of the sender. The server ignores PlayerId/PlayerName in it and fills them itself.

| Feld | Typ | Bedeutung |
|---|---|---|
| `Result` | `PlayerResult` | Final result. |

### Results

**Id** 67 · **Version** 1 · **Richtung** Server → clients · **Kanal** ReliableOrdered · **Klasse** `ResultsPacket`

Round results. When this arrives, the room is already back in the Lobby phase (#2).

| Feld | Typ | Bedeutung |
|---|---|---|
| `Results` | uint16 Anzahl + `PlayerResult`[] (≤ MaxPlayersPerRoom) | One entry per participant, best score first. |

### ClientMods

**Id** 6 · **Version** 1 · **Richtung** Client → server · **Kanal** ReliableOrdered · **Klasse** `ClientModsPacket`

IDs der aktivierten BSIPA-Plugins (≤ 200, je ≤ 48 Zeichen). Wird nach `Welcome` gesendet, vor `JoinRoom`. Ein manipulierter Client kann lügen: Das ist Fairness unter Freunden, kein Anti-Cheat (#5).

### RoomRules

**Id** 32 · **Version** 1 · **Richtung** Host → server, server → clients · **Kanal** ReliableOrdered · **Klasse** `RoomRulesPacket`

`ForbiddenModIds` (≤ 32, je ≤ 48 Zeichen, Groß/klein egal). Nur Host, nur in der Lobby. Der Server bereinigt die Liste (trim, doppelte entfernen), schickt sie allen und prüft alle Spieler neu: Regelverletzer verlieren „ready". `SetPlayerState(ready)` eines Verletzers → `ErrorCode.ForbiddenMods` mit Liste der zu deaktivierenden Mods. Force Start nimmt Verletzer nicht mit.

### Suggest / PlayerSuggestion

**Id** 33 / 34 · **Version** 1 · **Kanal** ReliableOrdered. `Suggestion` = optionales `LevelSelection` + optionale Modifier (`HasModifiers`, `ModifierFlags`, `SongSpeed`). Jeder Spieler darf in der Lobby einen Vorschlag machen (ersetzt den vorherigen, leer = löschen); der Server schickt ihn als `PlayerSuggestion` an alle (auch an den Absender). Wer beitritt, bekommt die bestehenden Vorschläge nach dem `RoomState`. Nach jeder Runde löscht der Server alle Vorschläge. Außerhalb der Lobby: `InvalidState`.

### SetAvatarLook / PlayerAvatarLook

**Id** 7 / 35 · **Version** 1 · **Kanal** ReliableOrdered. `AvatarLook` = bis zu 4 Einträge (`uint` Avatar-System-Hash + Bytes ≤ 1024) – die Avatar-Daten des Spiels, für XC undurchsichtig. Der Client sendet sie nach dem Verbinden und bei Änderungen; der Server merkt sie sich pro Verbindung, verteilt sie im Raum und tauscht sie beim Beitritt in beide Richtungen aus.

### RerollCode / RoomCodeChanged

**Id** 36 / 37 · **Version** 1 · **Kanal** ReliableOrdered. Der Host bittet um einen neuen Raum-Code (keine Nutzdaten); der Server vergibt einen freien Code, der alte funktioniert sofort nicht mehr, und meldet allen `RoomCodeChanged { RoomCode }`. Quick-Play-Räume haben keinen Host, also kein Reroll.

### RoomCountdown

**Id** 38 · **Version** 1 · **Kanal** ReliableOrdered. `Stage` `StartStage` (byte: `None` 0, `WaitingForMaps` 1, `Countdown` 2) + `EndServerMs` int64 (Frist bzw. Startzeit, 0 bei `None`). Gilt für eigene Räume (nach *Start*) und Quick Play: Quick Play startet, wenn alle bereit sind oder mindestens die Hälfte `QuickPlayPartialReadyWaitSec` (30 s) lang; der Server wählt per Abstimmung den meistgewünschten Vorschlag (gleiches Level und gleiche Schwierigkeit, bei Gleichstand der zuerst gemachte; ohne Modifier), schickt `SelectLevel` (ohne Vorschlag: zufälliger Song aus dem `SongPool` des Servers) und beginnt mit `WaitingForMaps` (Kandidaten = die Bereiten; wer dabei Unready drückt, fällt raus).

### CancelStart

**Id** 48 · **Version** 1 · **Richtung** Host → server · **Kanal** ReliableOrdered · **Klasse** `CancelStartPacket`

Der Host bricht eine laufende Start-Sequenz (`WaitingForMaps` oder `Countdown`) in der Lobby ab. Der Server setzt `StartStage` zurück auf `None` und verteilt `RoomCountdown(None, 0)` an alle. Außerhalb der Lobby oder wenn kein Start läuft: `InvalidState`; für Nicht-Hosts: `NotHost`.

_Keine Felder._

### PickerChanged

**Id** 40 · **Version** 1. `PlayerId` int32: wer jetzt den Song wählt (Song-Auswahl-Modi). `RoomSettings.SongSelection` (`SongPickMode` byte): `HostPicks` 0 · `Vote` 1 (beim *Start* gewinnt der meistgewünschte Vorschlag, die Wahl des Hosts zählt als eine Stimme, bei Gleichstand der früheste) · `RoundRobin` 2 (nach jeder Runde der Nächste in Beitrittsreihenfolge) · `RandomPlayer` 3. `SelectLevel` dürfen Host und aktueller Picker.

### SetPlayerOptions / PlayerOptions

**Id** 41 / 42 · **Version** 1. `PlayerOptions`: bool `HasDifficulty` + byte `Difficulty` + bool `HasModifiers` + uint32 `Modifiers` (ohne Song-Geschwindigkeit). Der Client meldet seine eigene Wahl, der Server verteilt sie (auch an Neue beim Beitritt). Wirkt nur, wenn `RoomSettings.PerPlayerDifficulty`/`PerPlayerModifiers` an ist; jeder Client startet das Level dann mit seiner Wahl, Zuschauer mit der des Ziels. Ein Teilnehmer, der das Level mit `Quit` verlassen hat, darf per `JoinRound` wieder einsteigen.

### MapProgress / PlayerMapProgress

**Id** 43 / 44 · **Version** 1 · **Kanal** Sequenced. `Percent` byte (0–100, Server begrenzt). Der Client meldet beim Laden einer fehlenden Map den Fortschritt in 5-%-Schritten; der Server verteilt ihn mit `PlayerId` an die anderen (Spielerliste: „⬇ 45%").

### Map-Weitergabe

Für Maps, die nicht auf BeatSaver sind (Idee aus BeatUpRcelyte, Umsetzung über HTTP):
```
Client ── RequestMapShare(hash) ──► Server   (nur der Hash der aktuellen Auswahl des Raums)
  Server hat sie schon ──► MapShareStatus(hash, true)
  sonst ── UploadMapShare(hash, einmal-token) ──► ein Spieler mit MapAvailability Ready
           Spieler ── PUT /maps/{hash}?token=… (Zip, ≤ MaxSharedMapMb) ──► Server
  Server ── MapShareStatus(hash, true) ──► alle Wartenden   (false: niemand hat sie / Upload-Zeitüberschreitung)
Client ── GET /maps/{hash} ──► Zip prüfen (flach, nur .dat/.json/.egg/.ogg/.wav/.png/.jpg, ≤ 150 MB entpackt,
          Requirements nur Chroma/Noodle/Mapping Extensions) ─► entpacken nach CustomLevels/XC shared <hash>
```
Der Server öffnet die Archive nie; er hält sie höchstens `SharedMapLifetimeMin` (60 min) und insgesamt `SharedMapCacheMb` (300 MB).

### NoteEvents / PlayerNoteEvents

**Id** 71 / 72 · **Version** 1 · **Kanal** ReliableOrdered. Bis zu 64 `NoteEvent` je Paket, etwa 10 Pakete/s: float `NoteTimeSec` (Zeit der Note in der Map) · byte `LineIndex` · byte `LineLayer` · byte `Color` (0 links, 1 rechts, 255 Bombe) · byte `Result` (`GoodCut`, `BadCut`, `Miss`, `BombHit`) · uint16 `Score` (derzeit 0). Nur von aktiven Teilnehmern im Spiel; der Server verteilt sie an alle anderen. Zuschauer spielen die Map lokal synchron und lösen die passende Note bei einem Treffer auf (Live-Replay, #3 Stufe B); die Bahnen der anderen leuchten pro Note auf. Grundlage für spätere Replays.

### PlayerPings

**Id** 39 · **Version** 1 · **Kanal** ReliableOrdered. Alle 2 s pro Raum: uint16 Anzahl (≤ MaxPlayersPerRoom) + je int32 `PlayerId` und uint16 Round-Trip-Zeit in ms (vom Server gemessen, ENet `Peer.RoundTripTime`, auf 65535 begrenzt). Anzeige in der Spielerliste.

### JoinRound

**Id** 68 · **Version** 1 · **Richtung** Client → server · **Kanal** ReliableOrdered · **Klasse** `JoinRoundPacket`

Einsteigen in die laufende Runde (#6). Nur in Phase `Playing` und nur für Raum-Mitglieder, die nicht schon mitspielen (sonst `InvalidState`). Der Server schickt dem Einsteiger `LoadLevel` (`AllowScoreSubmission = false`, wie Practice). Nach dessen `LevelLoaded` schickt er **allen** `LevelStart` mit **unveränderter** Startzeit und neuer Teilnehmerliste. Der Einsteiger erscheint in den Ergebnissen wie alle anderen.

_Keine Felder._

### StopRound

**Id** 73 · **Version** 1 · **Richtung** Host → server · **Kanal** ReliableOrdered · **Klasse** `StopRoundPacket`

Der Host beendet eine ladende (`Loading`) oder laufende (`Playing`) Runde sofort für alle Spieler (z. B. wenn der Host vorzeitig in die Lobby zurückgekehrt ist). Der Server schließt die Runde ab, schickt `ResultsPacket` (in `Playing` mit den bis dahin gemeldeten Ergebnissen bzw. `DidNotFinish` für noch laufende Teilnehmer, in `Loading` leer) und setzt den Raum zurück in `RoomPhase.Lobby`. Laufende Clients kehren automatisch in die Lobby zurück. In `RoomPhase.Lobby`: `InvalidState`; für Nicht-Hosts: `NotHost`.

_Keine Felder._

### PoseUpdate / PlayerPose

**Id** 69 / 70 · **Version** 1 · **Kanal** Sequenced · Klassen `PoseUpdatePacket` (Client → Server: `Pose`), `PlayerPosePacket` (Server → alle anderen: `PlayerId` + `Pose`).

Kopf und Hände (Avatare, Phase 5), Standard 30 Hz (`PoseSendRateHz`). Der Server leitet in jeder Phase weiter, prüft aber `PlayerPose.IsValid()` (Positionen ≤ 50 m, Rotationen annähernd Einheits-Quaternionen) und verwirft Ungültiges ohne Fehlermeldung.

### Voice-Chat

**Ids** 90–96 · **Version** 1 · Unabhängig von Multiplayer-Räumen nutzbar (Standalone Lobby-Code, Multiplayer-Only oder Auto-Switch via `IXcRoomContext`).

- **`JoinVoiceChannel` (90, C → S, ReliableOrdered):** `ChannelKey` (32 Bytes SHA-256 via `VoiceChannelKey.FromLobbyCode` mit Domäne `"xc-voice-v1:"` oder `FromRoomToken` mit Domäne `"xc-voice-room-v1:"`), `DisplayName` (≤ 32 Zeichen), `IsMuted` (bool). Bei vollem Channel antwortet der Server mit `ErrorCode.RoomFull`.
- **`LeaveVoiceChannel` (91, C → S, ReliableOrdered):** Keine Felder; verlässt den aktuellen Voice-Channel (Verbindung bleibt offen).
- **`VoiceChannelState` (92, S → C, ReliableOrdered):** `Peers` (`uint16` Anzahl ≤ 32 + `VoicePeer[]`) – Snapshot direkt nach Beitritt.
- **`VoicePeerJoined` (93, S → C, ReliableOrdered):** `Peer` (`VoicePeer`) – an bestehende Mitglieder.
- **`VoicePeerLeft` (94, S → C, ReliableOrdered):** `PeerId` (`int32`).
- **`VoiceMuteState` (95, C ↔ S, ReliableOrdered):** `PeerId` (`int32`, vom Server überschrieben), `IsMuted` (bool).
- **`VoiceAudio` (96, C ↔ S, Kanal `Voice` = ENet Kanal 3 unreliable sequenced):** `SenderId` (`int32`, vom Server überschrieben), `Sequence` (`uint16`), `OpusFrame` (`uint16` Länge + Bytes, max. 512 Bytes, 48 kHz Mono 20 ms Opus). Eigener Rate-Limiter auf dem Server (`VoicePacketsPerSecond = 65`, `VoicePacketBurst = 130`), sodass 50-Hz-Audio niemals Lobby-/Gameplay-Pakete drosselt.

*Koexistenz:* Meldet ein Client im `HelloPacket` die Capability `"XC.Voice"` ohne `"XC.Multiplayer"`, behandelt der Server die Verbindung als reine Voice-Session (`IsVoiceOnly`), die sich mit der Multiplayer-Session derselben `UserId` nicht gegenseitig verdrängt.

## 4. Modelle (`XC.Protocol.Models`)

| Modell | Felder |
|---|---|
| `PlayerInfo` | `PlayerId` int32 · `UserId` string ≤ 64 (vom Server gegenüber anderen Clients geleert) · `Name` string ≤ 32 · `Platform` byte |
| `RoomPlayer` | `Info` PlayerInfo · `IsReady` bool · `MapAvailability` byte |
| `LevelRef` | `LevelId` string ≤ 128 (`custom_level_<40-Hex-SHA1>` für Custom-Maps) · `Characteristic` string ≤ 32 · `Difficulty` byte |
| `LevelSelection` | `Level` LevelRef · `SongName`/`SongAuthor`/`Mapper` string ≤ 96 · `Modifiers` uint32 (Flags) · `SongSpeed` byte · v2 (`SelectLevel` v2 / `RoomState` v6): `RequiredCapabilities` uint16 Anzahl (≤ 16) + string[] (≤ 64 Zeichen, SongCore-Anforderungen wie `Chroma`, `Noodle Extensions`, `Mapping Extensions`, `Vivify`) |
| `Suggestion` | `Level` (bool + `LevelSelection`) · `HasModifiers` bool · `Modifiers` uint32 · `SongSpeed` byte |
| `PlayerOptions` | `HasDifficulty` bool · `Difficulty` byte · `HasModifiers` bool · `Modifiers` uint32 |
| `AvatarLook` | uint16 Anzahl (≤ 4) + je `uint32` TypeHash + Bytes (uint16 Länge, ≤ 1024) |
| `PlayerPose` | `Head`, `LeftHand`, `RightHand`: je `float[7]` = Position xyz + Rotation xyzw (Meter, Unity-Achsen, im eigenen Spielbereich), 84 Bytes |
| `NoteEvent` | `NoteTimeSec` float · `LineIndex` byte · `LineLayer` byte · `Color` byte · `Result` byte · `Score` int16 |
| `RoomSettings` | Basis: `MaxPlayers` byte (2–10, nie unter aktueller Spielerzahl) · `ResultsTimeoutSec` uint16 (0–120, Standard 10) · `AllowScoreSubmission` bool (E4). Extras (v2): `IsPublic` bool · `Layout` `PlayerLayout` byte (`Lanes` = 0, `Gallery` = 1, `Front` = 2). Extras 2 (v3 / `RoomState` v4): `CountdownSec` byte (0–30, Standard = Server-Option `StartCountdownSec`) · `SkipResults` bool · `SongSelection` byte · `PerPlayerDifficulty` bool · `PerPlayerModifiers` bool |
| `ScoreSnapshot` | `Score` int32 · `AccuracyBasisPoints` uint16 (10000 = 100 %) · `Combo` int32 · `Misses` int32 · `SongTimeMs` int32 · `EnergyPercent` byte (0–100) |
| `PlayerResult` | `PlayerId` int32 · `PlayerName` string ≤ 32 · `EndReason` byte · `Score` int32 · `AccuracyBasisPoints` uint16 · `Misses` int32 · `MaxCombo` int32 |
| `VoicePeer` | `PeerId` int32 · `DisplayName` string ≤ 32 · `IsMuted` bool |
| `VoiceChannelKey` | Hilfsklasse (kein Wire-Modell): SHA-256-Ableitung (32 Bytes) aus Lobby-Code (`"xc-voice-v1:"`) oder Raum-Voice-Token (`"xc-voice-room-v1:"`) |

**Enums:** `Platform` (Unknown, Steam, Oculus) · `RoomKind` (Custom, QuickPlay) · `RoomPhase` (Lobby, Loading, Playing) · `StartStage` (None, WaitingForMaps, Countdown) · `PlayerLayout` (Lanes, Gallery, Front) · `SongPickMode` (HostPicks, Vote, RoundRobin, RandomPlayer) · `MapAvailability` (Unknown, Downloading, Ready, Unavailable, MissingMods, NeedsDownload) · `Difficulty` (Easy…ExpertPlus) · `DifficultyMask` (Flags: Easy…ExpertPlus, All) · `SongSpeed` (Normal, Faster, Slower, SuperFast) · `LevelEndReason` (Cleared, Failed, Quit, DidNotFinish) · `NoteResult` (GoodCut, BadCut, Miss, BombHit) · `PlayerLeftReason` (Left, Kicked, Disconnected) · `ModifierFlags` (NoFail, InstaFail, BatteryEnergy, NoBombs, NoWalls, NoArrows, GhostNotes, DisappearingArrows, SmallNotes, ProMode, StrictAngles, ZenMode).

### ErrorCode
| Wert | Name | Bedeutung |
|---|---|---|
| 0 | Unknown | Unbestimmt (siehe Text) |
| 1 | IncompatibleProtocol | Protokollversion passt nicht (fatal) |
| 2 | HandshakeRequired | Erstes Paket muss Hello sein / Timeout (fatal) |
| 3 | InvalidPacket | Paket ungültig |
| 4 | RateLimited | Zu viele Pakete (120/s, Burst 240), Pakete verworfen |
| 5 | ServerFull | Keine Kapazität |
| 10 | RoomNotFound | Raum-Code unbekannt |
| 11 | RoomFull | Raum voll |
| 12 | NotHost | Nur der Host darf das |
| 13 | NotInRoom | Erfordert einen Raum |
| 14 | AlreadyInRoom | Schon in einem Raum |
| 15 | InvalidState | In dieser Raum-Phase nicht erlaubt |
| 16 | MapNotReady | Ready ohne lokal verfügbare Map |
| 17 | NotAllReady | Start ohne Force, aber nicht alle bereit |
| 18 | PlayerNotFound | Zielspieler nicht im Raum |
| 19 | Kicked | Vom Host entfernt |
| 20 | NoLevelSelected | Kein Level gewählt |
| 21 | RoundCancelled | Niemand konnte laden, Runde abgebrochen |
| 22 | ForbiddenMods | Ready verweigert: verbotene Mods aktiv (#5) |
| 23 | Replaced | Derselbe Nutzer hat sich neu verbunden; diese ältere Verbindung wurde geschlossen (er bekommt beim Wiederbeitritt innerhalb von 60 s seine Host-Rechte zurück) |

**Stau-Schutz:** Staut sich bei einer Verbindung die zuverlässige Warteschlange (> 32 Pakete), verwirft der Server für sie `Sequenced`-Pakete (Posen, Live-Scores), bis sie wieder frei ist.

## 5. REST

| Methode | Pfad | Antwort |
|---|---|---|
| `GET` | `/status` | `200 { name, version, protocolVersion, udpPort, rooms, players }` |
| `POST` | `/rooms` | `201 { code, hostKey, udpPort }` · `503` Server voll · `429` mehr als 10/min pro IP |
| `GET` | `/rooms/{code}` | `200 { code, playerCount, maxPlayers, phase, songName, name, kind, difficulties }` · `404` |
| `PUT` | `/maps/{hash}?token=…` | Map-Weitergabe: Upload des angefragten Spielers (`204`, `400` ungültiger Token/Hash, `413` zu groß, `429` Rate-Limit); Token wird vor dem Lesen des Bodys geprüft |
| `GET` | `/maps/{hash}` | Map-Weitergabe: Zip herunterladen (`404`, wenn nicht vorhanden oder ungültiger Hash, `429` Rate-Limit) |
| `GET` | `/rooms` | `200 [ … ]` öffentliche Räume mit Spielern (gleiche Felder) für den Server-Browser |
| `POST` | `/quickplay?difficulties=<mask>` | `200 { code, udpPort }`: offener Quick-Play-Raum mit genau diesem Filter, sonst neu erstellt · `503` · `429` |

`hostKey` ist geheim und nur für den Ersteller gedacht. `GET /rooms/{code}` gibt bewusst **keine** User-IDs heraus.

