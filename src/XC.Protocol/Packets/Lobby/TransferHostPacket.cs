#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Host → server: Give host rights to another player.</summary>
    /// <remarks>
    /// Id: TransferHost · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#transferhost
    /// </remarks>
    public sealed class TransferHostPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4;

        /// <inheritdoc />
        public PacketId Id => PacketId.TransferHost;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>New host.</summary>
        public int PlayerId { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
        }
    }
}
