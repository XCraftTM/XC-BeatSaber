#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: The room has a new host.</summary>
    /// <remarks>
    /// Id: HostChanged · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#hostchanged
    /// </remarks>
    public sealed class HostChangedPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4;

        /// <inheritdoc />
        public PacketId Id => PacketId.HostChanged;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>New host.</summary>
        public int HostPlayerId { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(HostPlayerId);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            HostPlayerId = reader.ReadInt();
        }
    }
}
