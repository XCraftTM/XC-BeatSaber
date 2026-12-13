# Feature: XC Voice Chat (`XC.Voice`)

> PC 1.40.8 and 1.44.1, Quest 1.40.8 and 1.45.3. The PC 1.40.8 `voice-chat` scenario covers the settings and a local voice bot. Native and managed tests use synthetic signals. Physical microphone and acoustic tests remain necessary.


---

## 1. Vision & Behavior

`XC.Voice` is a **standalone XC module** for voice chat in Beat Saber — **not limited to multiplayer**.

### Operating Modes (`VoiceMode` in module settings)
1. **Lobby Code (`LobbyCode`, default for game-wide voice chat):**
   - Configure a **voice code** in the mod settings (e.g., `friends-42`, up to 32 characters).
   - Whenever the game starts with the `XC.Voice` module enabled and a code configured, `XC.Voice` automatically connects to that voice channel.
   - The connection is made once the platform user (name and id) is known, so nobody sees a placeholder name: PC awaits the lookup; Quest waits for it up to 15 s after boot, then connects as `QuestPlayer` and reconnects when the real identity arrives.
   - Everyone else using the same code is **immediately audible** — in the main menu, while browsing songs, during solo levels, and in multiplayer lobbies.
2. **Multiplayer Only (`MultiplayerOnly`):**
   - Classic multiplayer voice chat: `XC.Voice` connects **only** while the player is inside an XC multiplayer room, and disconnects again upon leaving.
3. **Automatic Switch (`AutoSwitch`, optional):**
   - Stays in your personal `LobbyCode` channel outside of multiplayer; automatically switches to the room's voice channel when joining an XC multiplayer room, and switches back to your code channel upon leaving.

---

## 2. Module Decoupling (`XC.Core.Api`)

Per `AGENTS.md` Rule 3, modules must not reference each other directly (`XC.Voice` does **not** reference `XC.Multiplayer`).

Instead, `XC.Core.Api` provides a small optional bridge:
- `IXcRoomContext` (bound as a singleton in `XC.Core`):
  - `string? ActiveRoomCode { get; }`
  - `string? ActiveVoiceToken { get; }` (provided by the server when joining a room, preventing unauthorized eavesdropping on private multiplayer rooms)
  - `event Action? RoomChanged;`
- `XC.Multiplayer` sets/clears this context when entering/leaving a room.
- `XC.Voice` reads `IXcRoomContext` (while working completely standalone even if `XC.Multiplayer` is not installed).

---

## 3. Settings & In-Game Controls

The main view shows mute, voice and activation modes, master volume and **Noise and echo reduction**. The code field appears for modes that use it. Button and controller choices appear for Hold and Toggle. **Advanced settings** contains server, microphone, gate and HUD controls. Changing modes preserves hidden values.

PC settings are stored in `UserData/XC/XC.Voice.json`.

| Field | Type | Default | Description |
|---|---|---|---|
| `Mode` | `VoiceMode` | `LobbyCode` | `LobbyCode`, `MultiplayerOnly`, or `AutoSwitch` |
| `ChannelCode` | `string` | `""` | Code for the persistent voice channel (min. 4, max. 32 characters; maskable in the UI) |
| `ServerUrl` | `string` | `https://xcbsmp.xcrafttm.dev` | XC server address (same server as multiplayer) |
| `InputDevice` | `string` | `""` | Microphone name (PC; empty = system default) |
| `MasterVolume` | `float` | `1.0` | Master output volume (0.0–2.0) |
| `MicGain` | `float` | `1.0` | Microphone gain (0.2–3.0) |
| `VoiceCleanup` | `bool` | `true` | Reduce background noise and echoes from XC voice playback before gain and activation. |
| `VadThreshold` | `float` | `0.02` | Voice activity threshold (noise gate against breathing/ambient noise) |
| `StartMuted` | `bool` | `false` | Start muted |
| `ShowHudIndicator` | `bool` | `true` | Camera-locked visor HUD microphone icon in view (menu & gameplay) |
| `HudOpacity` | `float` | `0.75` | Maximum opacity of the microphone HUD icon (0.0–1.0) |
| `HudOffsetCamX` | `float` | `0.68` | Horizontal visor position in viewport (0.00 left to 1.00 right, 0.02 steps; default VR-calibrated bottom-right) |
| `HudOffsetCamY` | `float` | `0.30` | Vertical visor position in viewport (0.00 bottom to 1.00 top, 0.02 steps; default VR-calibrated bottom-right) |
| `HudOffsetCamZ` | `float` | `0.50` | Distance in front of camera in meters (0.30–1.20) |
| `ActivationMode` | `VoiceActivationMode` | `VoiceActivity` | `VoiceActivity` (noise gate), `Hold` (push-to-talk), or `Toggle` (mute/unmute on press) |
| `Keybind` | `VoiceKeybind` | `PrimaryButton` | VR controller button (`PrimaryButton`, `SecondaryButton`, `Trigger`, `StickPress`, `KeyboardV`; desktop `V` always works) |
| `KeybindController` | `VoiceKeybindController` | `Either` | Which VR controller triggers the bind (`Either`, `Left`, `Right`) |
| `PerUserVolume` | `Dictionary<string, float>` | `{}` | Per-speaker volume override (0 = locally muted) |

**Controls:**
- XC Menu → `Voice Chat` → status line (e.g., `Connected · Lobby · 2 user(s) · 24 ms` or `PTT` / `Muted`) + gear icon for settings.
- **Visor Overlay HUD** (modeled after `BeatSaberMultiplayerChat/UI/Hud/HudVoiceIndicator.cs`): follows `Camera.main` as a lightweight, non-interactive microphone icon (`MicOn.png` green / `MicOff.png` red with smooth fade, Google Material Design Icons / Apache 2.0) + subtle active speaker names below it, configurable via Opacity, Offset X/Y/Z, and a Reset button.
- **Push-to-Talk / Push-to-Toggle**: VR controller input via `UnityEngine.XR.InputDevices` + desktop fallback `V`, with live helper text in the settings.

---

## 4. Audio Pipeline (PC & Quest)

- **Codec:** **Opus** (RFC 6716, BSD-3-Clause):
  - 48 kHz, mono, 20 ms frames (960 samples/frame → 50 packets/s only while speech is detected).
  - Bitrate: 24 kbps (VBR, `OPUS_APPLICATION_VOIP`), in-band FEC enabled for packet loss resilience; Packet Loss Concealment (PLC) for isolated dropped packets.
  - Libraries: **`Concentus 2.2.3`** (pure managed C#, `net452` build + `System.Memory`/`Buffers`/`Numerics.Vectors`/`Runtime.CompilerServices.Unsafe` shims in `Libs/` on PC; bit-compatible with native `libopus.so` on Quest ARM64).
- **Capture:**
  - PC: `UnityEngine.Microphone` (optionally WASAPI later for even lower latency), ring buffer, simple RMS VAD + 250 ms hold time (so word endings are not clipped).
  - Quest uses Android `RECORD_AUDIO` and AAudio.
  - Echo reduction compares each input frame against up to 300 ms of delayed XC voice audio. PC uses the loudest recent peer, Quest uses the playback mix. Strong matches are subtracted before a high-pass filter and adaptive three-band noise suppression. The reference does not include unrelated music, other apps or room reflections.
  - For a hardware check, compare the toggle off and on with a steady fan, one remote speaker, then simultaneous speech. Check quiet word endings, clipping and microphone feedback with the actual headset volume.
- **Playback:**
  - Per active speaker: small jitter buffer (~60–80 ms, 3–4 frames) + Opus decoder + dedicated `AudioSource` (`OnAudioFilterRead`).
  - This design allows enabling **optional 3D spatial audio** in multiplayer later (positioned at player avatars) without refactoring.

---

## 5. Protocol Design (`XC.Protocol/Packets/Voice/`)

The client keeps the requested channel separate from the confirmed one. It suspends transmission during a switch. On `RoomFull` it leaves the previous channel and retries with backoff.

Transport: unified UDP transport (Option A / ENet, see [`docs/quest-architecture.md`](../quest-architecture.md)). Audio frames travel over a dedicated **unreliable, sequenced** channel (`DeliveryChannel.Voice`, avoiding head-of-line blocking with lobby/gameplay traffic).

| Packet | Direction | Channel | Payload (Summary) |
|---|---|---|---|
| `JoinVoiceChannel` | C → S | ReliableOrdered | `ChannelKey` (32-byte SHA-256 of the code or MP voice token), `DisplayName`, `IsMuted` |
| `LeaveVoiceChannel` | C → S | ReliableOrdered | – |
| `VoiceChannelState` | S → C | ReliableOrdered | `Peers[]` (`PeerId`, `DisplayName`, `IsMuted`) |
| `VoicePeerJoined` | S → C | ReliableOrdered | `PeerId`, `DisplayName`, `IsMuted` |
| `VoicePeerLeft` | S → C | ReliableOrdered | `PeerId` |
| `VoiceMuteState` | C ↔ S | ReliableOrdered | `PeerId` (S→C), `IsMuted` |
| `VoiceAudio` | C ↔ S | Sequenced (Voice) | `SenderId` (S→C), `Sequence` (`ushort`), `OpusFrame` (`byte[]`, max 512 bytes) |

---

## 6. Server Logic (`XC.Server/Voice/`)

- **Pure SFU / Relay:** The server does not decode audio (negligible CPU load); it forwards `VoiceAudio` packets directly to all other members of the same voice channel (with congestion protection: if a peer's queue is full, audio packets for that peer are dropped).
- **Privacy & Security:**
  - Clients send lobby codes hashed as `SHA-256("xc-voice-v1:" + normalizedCode)` → the server never sees or logs the plaintext code, and voice channels **never** appear in `GET /rooms`.
  - For `MultiplayerOnly`, the server generates a random `VoiceToken` per room and delivers it only to room members inside `RoomStatePacket`.
  - **Limits:** max 512 bytes per audio frame, max 65 audio packets/s per sender (50 Hz + headroom), configurable max participants per voice channel (default 16), automatic cleanup of empty channels.

---

## 7. Test Plan

1. **Unit Tests (`XC.Protocol.Tests`, `XC.Server.Tests`):** packet round-trips, size limits, channel join/leave, relay isolated to the same channel, rate-limit drops.
2. **FakeClient:** bot mode `--voice-code <code> --voice-tone` streams valid Opus test frames (sine wave) → PC/Quest client must hear the tone immediately upon game launch.
3. **In-Game (PC & Quest):**
   - Launch the game with `Mode = LobbyCode` → connects without opening the multiplayer menu; audio continues during solo songs.
   - Switch to `MultiplayerOnly` → disconnects in the menu and connects automatically upon joining a multiplayer room.
   - Live-disable the module in the XC menu → microphone capture stops immediately and the connection closes.
