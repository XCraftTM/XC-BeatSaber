#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Voice
{
    /// <summary>Client → server: leave the current voice channel.</summary>
    /// <remarks>
    /// Id: LeaveVoiceChannel (91) · Version: 1 · Channel: ReliableOrdered · Docs: docs/features/voice-chat.md
    /// </remarks>
    public sealed class LeaveVoiceChannelPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 0;

        /// <inheritdoc />
        public PacketId Id => PacketId.LeaveVoiceChannel;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
        }
    }
}
