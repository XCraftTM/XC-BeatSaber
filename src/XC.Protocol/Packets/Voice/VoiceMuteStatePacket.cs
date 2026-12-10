#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Voice
{
    /// <summary>Client → server and server → clients: microphone mute state changed.</summary>
    /// <remarks>
    /// Id: VoiceMuteState (95) · Version: 1 · Channel: ReliableOrdered · Docs: docs/features/voice-chat.md
    /// Client → server sets <see cref="PeerId"/> to 0; the server fills in the sender's id.
    /// </remarks>
    public sealed class VoiceMuteStatePacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 5;

        /// <inheritdoc />
        public PacketId Id => PacketId.VoiceMuteState;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Peer whose mute state changed (filled by the server).</summary>
        public int PeerId { get; set; }

        /// <summary>True when muted.</summary>
        public bool IsMuted { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PeerId);
            writer.WriteBool(IsMuted);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PeerId = reader.ReadInt();
            IsMuted = reader.ReadBool();
        }
    }
}
