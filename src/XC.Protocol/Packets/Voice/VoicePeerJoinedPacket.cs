#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Voice
{
    /// <summary>Server → clients: another peer joined the voice channel.</summary>
    /// <remarks>
    /// Id: VoicePeerJoined (93) · Version: 1 · Channel: ReliableOrdered · Docs: docs/features/voice-chat.md
    /// </remarks>
    public sealed class VoicePeerJoinedPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = VoicePeer.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.VoicePeerJoined;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The peer that joined.</summary>
        public VoicePeer Peer { get; set; } = new VoicePeer();

        /// <inheritdoc />
        public void Write(XcWriter writer) => Peer.Write(writer);

        /// <inheritdoc />
        public void Read(XcReader reader, byte version) => Peer = VoicePeer.Read(reader);
    }
}
