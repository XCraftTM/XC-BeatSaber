#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Host → server: cancel a pending start sequence (map download wait or countdown).</summary>
    /// <remarks>
    /// Id: CancelStart · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#cancelstart
    /// </remarks>
    public sealed class CancelStartPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 0;

        /// <inheritdoc />
        public PacketId Id => PacketId.CancelStart;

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
