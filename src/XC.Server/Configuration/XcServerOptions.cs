#nullable enable
using System;
using System.Collections.Generic;
using XC.Protocol;

namespace XC.Server.Configuration
{
    /// <summary>
    /// Server settings, bound from the "XcServer" configuration section
    /// (appsettings.json or environment variables like XcServer__UdpPort).
    /// </summary>
    public sealed class XcServerOptions
    {
        /// <summary>Configuration section name.</summary>
        public const string SectionName = "XcServer";

        /// <summary>UDP port ENet listens on. 0 = any free port (tests).</summary>
        public int UdpPort { get; set; } = ProtocolInfo.DefaultUdpPort;

        /// <summary>
        /// UDP port announced to clients via REST. Differs from <see cref="UdpPort"/>
        /// when Docker or a router maps the port. 0 = same as <see cref="UdpPort"/>.
        /// </summary>
        public int PublicUdpPort { get; set; }

        /// <summary>Maximum simultaneous UDP connections.</summary>
        public int MaxConnections { get; set; } = 200;

        /// <summary>Maximum number of rooms.</summary>
        public int MaxRooms { get; set; } = 50;

        /// <summary>Upper limit for a room's player count (hosts can only lower it).</summary>
        public int MaxPlayersPerRoom { get; set; } = ProtocolInfo.MaxPlayersPerRoom;

        /// <summary>
        /// How long participants have to load a level. BeatTogether uses 15 s,
        /// which works well in practice (PLAN.md 2.1).
        /// </summary>
        public int LoadTimeoutSec { get; set; } = 15;

        /// <summary>
        /// Delay between sending LevelStart and the actual song start, so the
        /// packet reaches every client in time. BeatTogether uses 500 ms + buffer.
        /// Clients show the vanilla "Ready, Set, Go" countdown in this time, so it is
        /// ~3 s of countdown plus a safety margin.
        /// </summary>
        public int StartLeadMs { get; set; } = 3500;

        /// <summary>Default application-level heartbeat timeout in seconds.</summary>
        public const int DefaultHeartbeatTimeoutSec = 20;

        /// <summary>Minimum allowed value for <see cref="HeartbeatTimeoutSec"/>.</summary>
        public const int MinHeartbeatTimeoutSec = 5;

        /// <summary>Maximum allowed value for <see cref="HeartbeatTimeoutSec"/>.</summary>
        public const int MaxHeartbeatTimeoutSec = 300;

        /// <summary>Connections that do not send Hello within this time are dropped.</summary>
        public int HandshakeTimeoutSec { get; set; } = 5;

        /// <summary>
        /// Handshake-completed sessions that send no application-level packets (pings, poses,
        /// scores, etc.) for this many seconds are disconnected and removed from their lobby.
        /// </summary>
        public int HeartbeatTimeoutSec { get; set; } = DefaultHeartbeatTimeoutSec;

        /// <summary>Empty (or never joined) rooms are deleted after this time.</summary>
        public int EmptyRoomTimeoutSec { get; set; } = 120;

        /// <summary>Safety net: a round is ended after this time even without results.</summary>
        public int MaxRoundDurationMin { get; set; } = 30;

        /// <summary>Sustained packet rate allowed per connection.</summary>
        public int PacketsPerSecond { get; set; } = 120;

        /// <summary>Short bursts allowed above <see cref="PacketsPerSecond"/>.</summary>
        public int PacketBurst { get; set; } = 240;

        /// <summary>How often timeouts are checked.</summary>
        public int TickIntervalMs { get; set; } = 50;

        /// <summary>
        /// Trust X-Forwarded-For from the reverse proxy (needed for per-IP REST rate
        /// limits behind Nginx Proxy Manager). Only enable when the HTTP port is not
        /// reachable from the internet directly.
        /// </summary>
        public bool TrustForwardedHeaders { get; set; }

        /// <summary>POST /rooms requests allowed per client IP and minute.</summary>
        public int RoomCreationsPerMinute { get; set; } = 10;

        /// <summary>After "Start": how long players without the map get to download it, in seconds.</summary>
        public int MapWaitSec { get; set; } = 30;

        /// <summary>Lobby countdown once everybody has the map, in seconds (unready/leave blocked).</summary>
        public int StartCountdownSec { get; set; } = 5;

        /// <summary>
        /// Quick Play: if only some players are ready, the countdown starts anyway after this
        /// many seconds (at least half of them must be ready).
        /// </summary>
        public int QuickPlayPartialReadyWaitSec { get; set; } = 30;

        /// <summary>Map sharing (maps not on BeatSaver): largest archive in MB.</summary>
        public int MaxSharedMapMb { get; set; } = 50;

        /// <summary>Map sharing: all cached archives together, MB (oldest are dropped first).</summary>
        public int SharedMapCacheMb { get; set; } = 300;

        /// <summary>Map sharing: how long an archive stays downloadable, minutes.</summary>
        public int SharedMapLifetimeMin { get; set; } = 60;

        /// <summary>Map sharing: how long the server waits for the asked player to upload, seconds.</summary>
        public int MapShareUploadTimeoutSec { get; set; } = 60;

        /// <summary>Maximum simultaneous peers in a single voice channel.</summary>
        public int MaxVoicePeersPerChannel { get; set; } = 16;

        /// <summary>Sustained voice audio packets per second allowed per connection (50 Hz nominal).</summary>
        public int VoicePacketsPerSecond { get; set; } = 65;

        /// <summary>Short burst of voice audio packets allowed per connection.</summary>
        public int VoicePacketBurst { get; set; } = 130;

        /// <summary>
        /// Quick Play: songs the server picks from when the players are ready but nobody
        /// suggested one (only songs with a difficulty the room allows). Empty = wait for a suggestion.
        /// </summary>
        public List<PoolSong> SongPool { get; set; } = new List<PoolSong>();

        /// <summary>Returns the UDP port clients should connect to.</summary>
        public int GetPublicUdpPort(int actualPort) => PublicUdpPort > 0 ? PublicUdpPort : actualPort;

        /// <summary>Returns <see cref="HeartbeatTimeoutSec"/> validated and clamped to a safe range.</summary>
        public int GetEffectiveHeartbeatTimeoutSec() =>
            HeartbeatTimeoutSec <= 0
                ? DefaultHeartbeatTimeoutSec
                : Math.Clamp(HeartbeatTimeoutSec, MinHeartbeatTimeoutSec, MaxHeartbeatTimeoutSec);
    }
}
