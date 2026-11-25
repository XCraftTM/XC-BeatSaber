#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Host → server: replace the room code (the old one stops working).</summary>
    /// <remarks>
    /// Id: RerollCode · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#rerollcode
    /// </remarks>
    public sealed class RerollCodePacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 0;

        /// <inheritdoc />
        public PacketId Id => PacketId.RerollCode;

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
