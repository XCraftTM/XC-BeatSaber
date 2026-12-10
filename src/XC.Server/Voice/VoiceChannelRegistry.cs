#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets.Voice;
using XC.Server.Configuration;
using XC.Server.Hub;

namespace XC.Server.Voice
{
    /// <summary>
    /// Manages active voice channels keyed by 32-byte SHA-256 channel hashes.
    /// Completely independent of multiplayer game rooms so standalone lobby-code voice works.
    /// </summary>
    /// <remarks>Not thread-safe; <see cref="ServerHub"/> serializes all calls.</remarks>
    internal sealed class VoiceChannelRegistry
    {
        private readonly Dictionary<string, VoiceChannel> _channels = new Dictionary<string, VoiceChannel>(StringComparer.Ordinal);
        private readonly XcServerOptions _options;
        private readonly IPacketSink _sink;
        private readonly ILogger _logger;

        public VoiceChannelRegistry(XcServerOptions options, IPacketSink sink, ILoggerFactory loggerFactory)
        {
            _options = options;
            _sink = sink;
            _logger = loggerFactory.CreateLogger<VoiceChannelRegistry>();
        }

        public int ChannelCount => _channels.Count;

        public ErrorCode? Join(PlayerSession session, byte[] channelKey, string displayName, bool isMuted)
        {
            if (!VoiceChannelKey.IsValid(channelKey))
            {
                return ErrorCode.InvalidPacket;
            }

            string hex = VoiceChannelKey.ToHex(channelKey);
            int maxPeers = Math.Max(1, Math.Min(_options.MaxVoicePeersPerChannel, VoiceChannelStatePacket.MaxPeersPerChannel));

            // Check capacity on the target channel before leaving the previous one (unless re-joining same channel).
            if (!string.Equals(session.VoiceChannelHex, hex, StringComparison.Ordinal)
                && _channels.TryGetValue(hex, out VoiceChannel? existing)
                && existing.Count >= maxPeers)
            {
                return ErrorCode.RoomFull;
            }

            Leave(session);

            if (!_channels.TryGetValue(hex, out VoiceChannel? channel))
            {
                channel = new VoiceChannel(hex);
                _channels[hex] = channel;
            }

            string name = SanitizeDisplayName(displayName, session.Info.Name);
            var member = new VoiceMember(session, name, isMuted);
            session.VoiceChannelHex = hex;
            channel.Add(member, _sink);
            _logger.LogInformation("Voice channel {Channel}: peer {PeerId} joined ({Count}/{Max}).",
                ShortHash(hex), session.SessionId, channel.Count, maxPeers);
            return null;
        }

        public void Leave(PlayerSession session)
        {
            string? hex = session.VoiceChannelHex;
            if (hex == null)
            {
                return;
            }

            session.VoiceChannelHex = null;
            if (!_channels.TryGetValue(hex, out VoiceChannel? channel))
            {
                return;
            }

            if (channel.Remove(session.SessionId, _sink))
            {
                _logger.LogInformation("Voice channel {Channel}: peer {PeerId} left ({Count} remaining).",
                    ShortHash(hex), session.SessionId, channel.Count);
            }

            if (channel.IsEmpty)
            {
                _channels.Remove(hex);
            }
        }

        public void SetMute(PlayerSession session, bool isMuted)
        {
            if (session.VoiceChannelHex != null && _channels.TryGetValue(session.VoiceChannelHex, out VoiceChannel? channel))
            {
                channel.SetMute(session.SessionId, isMuted, _sink);
            }
        }

        public void RelayAudio(PlayerSession session, VoiceAudioPacket packet, long nowMs)
        {
            if (session.VoiceChannelHex == null)
            {
                return;
            }

            byte[] frame = packet.OpusFrame;
            if (frame.Length == 0 || frame.Length > VoiceAudioPacket.MaxOpusFrameBytes)
            {
                return;
            }

            if (!session.VoiceRateLimiter.TryTake(nowMs))
            {
                return;
            }

            if (_channels.TryGetValue(session.VoiceChannelHex, out VoiceChannel? channel))
            {
                channel.RelayAudio(session.SessionId, packet.Sequence, frame, _sink);
            }
        }

        private static string SanitizeDisplayName(string requested, string fallback)
        {
            string cleaned = new string(requested.Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (cleaned.Length == 0)
            {
                cleaned = fallback;
            }

            return cleaned.Length <= ProtocolInfo.MaxPlayerNameLength
                ? cleaned
                : cleaned.Substring(0, ProtocolInfo.MaxPlayerNameLength);
        }

        private static string ShortHash(string hex) => hex.Length <= 8 ? hex : hex.Substring(0, 8);
    }
}
