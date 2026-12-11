# Feature: XC Voice Chat (`XC.Voice`)

> **Status:** 🟢 Implementiert & im Spiel getestet (1.40.8 fpfc: `voice-chat`-Szenario 31/31 grün; Protokoll, Server-SFU, PC-Modul `src/XC.Voice/` mit `Concentus 2.2.3`, FakeClient-Voice-Bot; VR-Mikrofon-Test & Quest C++ in Phase 14 offen)  
> **Zielplattformen:** PC (`1.40.8` aktiv, `1.44.1` geplant) und Quest (`1.40.8`, `1.45.3` geplant), Crossplay über `XC.Server`

---

## 1. Vision & Verhalten

`XC.Voice` ist ein **eigenständiges XC-Modul** für Sprachchat in Beat Saber – **nicht auf Multiplayer beschränkt**.

### Betriebsmodi (`VoiceMode` in den Modul-Einstellungen)
1. **Lobby-Code (`LobbyCode`, Standard für spielweiten Voice Chat):**
   - In den Mod-Einstellungen wird ein **Voice-Code** hinterlegt (z. B. `freundeskreis-42`, bis 32 Zeichen).
   - Sobald das Spiel mit aktivem `XC.Voice`-Modul startet und ein Code eingetragen ist, verbindet sich `XC.Voice` automatisch mit diesem Voice-Channel.
   - Alle anderen Spieler mit demselben Code sind **sofort hörbar** – im Hauptmenü, beim Song-Stöbern, während Solo-Levels und in der Lobby.
2. **Nur Multiplayer (`MultiplayerOnly`):**
   - Klassischer Multiplayer-Voice-Chat: `XC.Voice` verbindet sich **nur**, solange der Spieler sich in einem XC-Multiplayer-Raum befindet, und trennt sich beim Verlassen wieder.
3. **Automatischer Wechsel (`AutoSwitch`, optional):**
   - Außerhalb von Multiplayer im eigenen `LobbyCode`-Channel; beim Betreten eines XC-Multiplayer-Raums automatischer Wechsel in den Voice-Channel des Raums und beim Verlassen zurück in den eigenen Code-Channel.

---

## 2. Modul-Entkopplung (`XC.Core.Api`)

Gemäß `AGENTS.md` Regel 3 dürfen Module sich nicht direkt referenzieren (`XC.Voice` referenziert **nicht** `XC.Multiplayer`).

Dafür stellt `XC.Core.Api` eine kleine, optionale Brücke bereit:
- `IXcRoomContext` (gebunden als Singleton in `XC.Core`):
  - `string? ActiveRoomCode { get; }`
  - `string? ActiveVoiceToken { get; }` (vom Server beim Raum-Beitritt geliefert, verhindert unbefugtes Mithören privater MP-Räume)
  - `event Action? RoomChanged;`
- `XC.Multiplayer` setzt/leert diesen Kontext beim Betreten/Verlassen eines Raums.
- `XC.Voice` liest `IXcRoomContext` (funktioniert aber vollständig ohne installiertes `XC.Multiplayer`).

---

## 3. Einstellungen & Bedienung im Spiel

JSON-Config unter `UserData/XC/XC.Voice.json`:

| Feld | Typ | Standard | Beschreibung |
|---|---|---|---|
| `Mode` | `VoiceMode` | `LobbyCode` | `LobbyCode`, `MultiplayerOnly` oder `AutoSwitch` |
| `ChannelCode` | `string` | `""` | Code für den dauerhaften Voice-Channel (min. 4, max. 32 Zeichen; wird im UI maskierbar angezeigt) |
| `ServerUrl` | `string` | `http://127.0.0.1:5180` | XC-Server-Adresse (gleicher Server wie Multiplayer) |
| `InputDevice` | `string` | `""` | Mikrofon-Name (PC; leer = Systemstandard) |
| `MasterVolume` | `float` | `1.0` | Gesamtlautstärke (0.0–2.0) |
| `MicGain` | `float` | `1.0` | Mikrofon-Verstärkung (0.2–3.0) |
| `VadThreshold` | `float` | `0.02` | Sprachaktivierungs-Schwellwert (Noise Gate gegen Atem-/Raumgeräusche) |
| `StartMuted` | `bool` | `false` | Gemutet starten |
| `ShowHudIndicator` | `bool` | `true` | Kamera-gekoppeltes Helm-Overlay-Mikrofon-Icon im Sichtfeld (Menü & Gameplay) |
| `HudOpacity` | `float` | `0.75` | Maximale Deckkraft des Mikrofon-HUD-Icons (0.0–1.0) |
| `HudOffsetCamX` | `float` | `0.68` | Horizontale Visier-Position im Viewport (0.00 links bis 1.00 rechts, 0.02-Schritte; Standard unten rechts VR-kalibriert) |
| `HudOffsetCamY` | `float` | `0.30` | Vertikale Visier-Position im Viewport (0.00 unten bis 1.00 oben, 0.02-Schritte; Standard unten rechts VR-kalibriert) |
| `HudOffsetCamZ` | `float` | `0.50` | Abstand vor der Kamera in Metern (0.30–1.20) |
| `ActivationMode` | `VoiceActivationMode` | `VoiceActivity` | `VoiceActivity` (Noise Gate), `Hold` (Push-to-Talk) oder `Toggle` (Mute/Unmute per Tastendruck) |
| `Keybind` | `VoiceKeybind` | `PrimaryButton` | VR-Controller-Taste (`PrimaryButton`, `SecondaryButton`, `Trigger`, `StickPress`, `KeyboardV`; Desktop-`V` funktioniert immer) |
| `KeybindController` | `VoiceKeybindController` | `Either` | Welcher VR-Controller auslöst (`Either`, `Left`, `Right`) |
| `PerUserVolume` | `Dictionary<string, float>` | `{}` | Individuelle Lautstärke pro Sprecher (0 = lokal stumm) |

**Bedienung:**
- XC-Menü → `Voice Chat` → Statuszeile (z. B. `Connected · Lobby · 2 user(s) · 24 ms` oder `PTT` / `Muted`) + Zahnrad-Einstellungen.
- **Helm-Overlay-HUD** (orientiert an `BeatSaberMultiplayerChat/UI/Hud/HudVoiceIndicator.cs`): folgt `Camera.main` als leichtes, nicht-interaktives Mikrofon-Icon (`MicOn.png` grün / `MicOff.png` rot mit weichem Fade, Google Material Design Icons / Apache 2.0) + dezente Sprecher-Namen darunter, konfigurierbar über Opacity, Offset X/Y/Z und Reset-Button.
- **Push-to-Talk / Push-to-Toggle**: VR-Controller-Eingabe per `UnityEngine.XR.InputDevices` + Desktop-Fallback `V`, mit Live-Erklärtext in den Einstellungen.

---

## 4. Audio-Pipeline (PC & Quest)

- **Codec:** **Opus** (RFC 6716, BSD-3-Clause):
  - 48 kHz, Mono, 20-ms-Frames (960 Samples/Frame → 50 Pakete/s nur während Sprache erkannt wird).
  - Bitrate: 24 kbps (VBR, `OPUS_APPLICATION_VOIP`), In-Band-FEC aktiviert für Paketverlust-Toleranz; Packet Loss Concealment (PLC) bei einzelnen Paketverlusten.
  - Bibliotheken: **`Concentus 2.2.3`** (pure managed C#, `net452`-Build + `System.Memory`/`Buffers`/`Numerics.Vectors`/`Runtime.CompilerServices.Unsafe`-Shims in `Libs/` auf PC; bitkompatibel mit nativem `libopus.so` auf Quest ARM64).
- **Aufnahme (Capture):**
  - PC: `UnityEngine.Microphone` (später optional WASAPI für noch niedrigere Latenz), Ringbuffer, einfacher RMS-VAD + 250 ms Hold-Time (damit Wortenden nicht abgeschnitten werden).
  - Quest: Android `RECORD_AUDIO`-Berechtigung + Oboe (`AAudio`/`OpenSL ES`) oder Unity `Microphone`.
- **Wiedergabe (Playback):**
  - Pro aktivem Sprecher ein kleiner Jitter-Buffer (~60–80 ms, 3–4 Frames) + Opus-Decoder + eigene `AudioSource` (`OnAudioFilterRead`).
  - Dadurch lässt sich später ohne Umbau **optionales 3D-Spatial-Audio** im Multiplayer (Position der Spieler-Avatare) aktivieren.

---

## 5. Protokoll-Entwurf (`XC.Protocol/Packets/Voice/`)

Transport: Einheitlicher UDP-Transport (Option A / ENet, siehe [`docs/quest-architecture.md`](../quest-architecture.md)). Audio-Frames laufen über einen eigenen **unzuverlässigen, sequenzierten** Kanal (`DeliveryChannel.Voice`, kein Head-of-Line-Blocking gegenüber Lobby/Gameplay).

| Paket | Richtung | Kanal | Inhalt (Kurzform) |
|---|---|---|---|
| `JoinVoiceChannel` | C → S | ReliableOrdered | `ChannelKey` (32-Byte SHA-256 des Codes oder MP-Voice-Token), `DisplayName`, `IsMuted` |
| `LeaveVoiceChannel` | C → S | ReliableOrdered | – |
| `VoiceChannelState` | S → C | ReliableOrdered | `Peers[]` (`PeerId`, `DisplayName`, `IsMuted`) |
| `VoicePeerJoined` | S → C | ReliableOrdered | `PeerId`, `DisplayName`, `IsMuted` |
| `VoicePeerLeft` | S → C | ReliableOrdered | `PeerId` |
| `VoiceMuteState` | C ↔ S | ReliableOrdered | `PeerId` (S→C), `IsMuted` |
| `VoiceAudio` | C ↔ S | Sequenced (Voice) | `SenderId` (S→C), `Sequence` (`ushort`), `OpusFrame` (`byte[]`, max. 512 Bytes) |

---

## 6. Server-Logik (`XC.Server/Voice/`)

- **Reiner SFU / Relay:** Der Server dekodiert kein Audio (vernachlässigbare CPU-Last), sondern leitet `VoiceAudio`-Pakete direkt an alle anderen Mitglieder desselben Voice-Channels weiter (mit Stau-Schutz: bei voller Queue werden Audio-Pakete für diesen Peer verworfen).
- **Datenschutz & Sicherheit:**
  - Lobby-Codes werden vom Client als `SHA-256("xc-voice-v1:" + normalizedCode)` gesendet → der Server kennt und loggt den Klartext-Code nicht, und Voice-Channels erscheinen **nie** in `GET /rooms`.
  - Für `MultiplayerOnly` generiert der Server pro Raum ein zufälliges `VoiceToken` und liefert es nur an Raum-Mitglieder im `RoomStatePacket`.
  - **Limits:** max. 512 Bytes pro Audio-Frame, max. 65 Audio-Pakete/s pro Sender (50 Hz + Reserve), max. konfigurierbare Teilnehmer pro Voice-Channel (Default 16), automatisches Aufräumen leerer Channels.

---

## 7. Testplan

1. **Unit-Tests (`XC.Protocol.Tests`, `XC.Server.Tests`):** Paket-Roundtrips, Größenlimits, Channel-Join/Leave, Relay nur innerhalb desselben Channels, Rate-Limit-Verwerfen.
2. **FakeClient:** Bot-Modus `--voice-code <code > --voice-tone` sendet gültige Opus-Testframes (Sinuston) → PC/Quest-Client muss den Ton sofort nach Spielstart hören.
3. **In-Game (PC & Quest):**
   - Spiel mit `Mode = LobbyCode` starten → Verbindung steht ohne Multiplayer-Menü, Ton läuft auch während Solo-Song.
   - Umschalten auf `MultiplayerOnly` → Verbindung trennt sich im Menü und verbindet sich automatisch beim Betreten eines MP-Raums.
   - Modul im XC-Menü live deaktivieren → Mikrofon-Capture stoppt sofort, Verbindung wird geschlossen.
