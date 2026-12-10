#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Voice
{
    /// <summary>Server → clients: a peer left the voice channel.</summary>
    /// <remarks>
    /// Id: VoicePeerLeft (94) · Version: 1 · Channel: ReliableOrdered · Docs: docs/features/voice-chat.md
    /// </remarks>
    public sealed class VoicePeerLeftPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4;

        /// <inheritdoc />
        public PacketId Id => PacketId.VoicePeerLeft;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Session/peer id that left.</summary>
        public int PeerId { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer) => writer.WriteInt(PeerId);

        /// <inheritdoc />
        public void Read(XcReader reader, byte version) => PeerId = reader.ReadInt();
    }
}
