#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Voice
{
    /// <summary>Server → client: current members of the joined voice channel.</summary>
    /// <remarks>
    /// Id: VoiceChannelState (92) · Version: 1 · Channel: ReliableOrdered · Docs: docs/features/voice-chat.md
    /// </remarks>
    public sealed class VoiceChannelStatePacket : IXcPacket
    {
        /// <summary>Maximum number of peers allowed in one voice channel.</summary>
        public const int MaxPeersPerChannel = 32;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + MaxPeersPerChannel * VoicePeer.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.VoiceChannelState;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Everybody currently in the voice channel (including the receiver).</summary>
        public List<VoicePeer> Peers { get; } = new List<VoicePeer>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteCount(Peers.Count, MaxPeersPerChannel);
            foreach (VoicePeer peer in Peers)
            {
                peer.Write(writer);
            }
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Peers.Clear();
            int count = reader.ReadCount(MaxPeersPerChannel);
            for (int i = 0; i < count; i++)
            {
                Peers.Add(VoicePeer.Read(reader));
            }
        }
    }
}
