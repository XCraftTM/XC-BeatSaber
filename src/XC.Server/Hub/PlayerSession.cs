#nullable enable
using System;
using System.Collections.Generic;
using System.Net;
using XC.Protocol.Models;
using XC.Server.Security;

namespace XC.Server.Hub
{
    /// <summary>One UDP connection and what the server knows about it.</summary>
    internal sealed class PlayerSession
    {
        public PlayerSession(int sessionId, long connectedAtMs, TokenBucket rateLimiter, TokenBucket voiceRateLimiter, string remoteIp = "")
        {
            SessionId = sessionId;
            ConnectedAtMs = connectedAtMs;
            LastActivityMs = connectedAtMs;
            RemoteIp = NormalizeRemoteIp(remoteIp);
            RateLimiter = rateLimiter;
            VoiceRateLimiter = voiceRateLimiter;
            Info = new PlayerInfo { PlayerId = sessionId };
        }

        /// <summary>Transport session id; also used as player id.</summary>
        public int SessionId { get; }

        /// <summary>Server time of the connection.</summary>
        public long ConnectedAtMs { get; }

        /// <summary>Server time of the most recent incoming application packet (initialized on connect).</summary>
        public long LastActivityMs { get; set; }

        /// <summary>Normalized remote peer IP address, or empty if unknown.</summary>
        public string RemoteIp { get; }

        /// <summary>True after a valid Hello.</summary>
        public bool IsHandshakeDone { get; set; }

        /// <summary>Identity (valid after the handshake).</summary>
        public PlayerInfo Info { get; }

        /// <summary>Code of the room the player is in, or null.</summary>
        public string? RoomCode { get; set; }

        /// <summary>Lowercase hex key of the voice channel the peer is in, or null.</summary>
        public string? VoiceChannelHex { get; set; }

        /// <summary>
        /// True when the client advertised XC.Voice without XC.Multiplayer, so it does not
        /// displace the same user's multiplayer session (and vice versa).
        /// </summary>
        public bool IsVoiceOnly { get; set; }

        /// <summary>Packet rate limiter of this connection (lobby/gameplay packets).</summary>
        public TokenBucket RateLimiter { get; }

        /// <summary>Dedicated rate limiter for high-frequency voice audio frames.</summary>
        public TokenBucket VoiceRateLimiter { get; }

        /// <summary>Server time when the last RateLimited error was sent (to avoid spamming it), or null.</summary>
        public long? LastRateLimitNoticeMs { get; set; }

        /// <summary>Enabled BSIPA plugin ids reported by the client (ClientMods, #5).</summary>
        public HashSet<string> ModIds { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Avatar look reported by the client (opaque game data), or null.</summary>
        public AvatarLook? AvatarLook { get; set; }

        /// <summary>Number of undecodable packets received.</summary>
        public int InvalidPacketCount { get; set; }

        /// <summary>Normalizes a peer IP string (trims whitespace and unwraps IPv4-mapped IPv6 addresses).</summary>
        public static string NormalizeRemoteIp(string? remoteIp)
        {
            string trimmed = (remoteIp ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return string.Empty;
            }

            if (IPAddress.TryParse(trimmed, out IPAddress? parsed))
            {
                if (parsed.IsIPv4MappedToIPv6)
                {
                    parsed = parsed.MapToIPv4();
                }

                return parsed.ToString();
            }

            return trimmed;
        }
    }
}
