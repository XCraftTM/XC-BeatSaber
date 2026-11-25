#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Connection
{
    /// <summary>Server → client: Clock sync answer.</summary>
    /// <remarks>
    /// Id: Pong · Version: 1 · Channel: ReliableUnordered · Docs: docs/protocol.md#pong
    /// </remarks>
    public sealed class PongPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 8 + 8;

        /// <inheritdoc />
        public PacketId Id => PacketId.Pong;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableUnordered;

        /// <summary>Echo of <see cref="PingPacket.ClientTimeMs"/>.</summary>
        public long ClientTimeMs { get; set; }

        /// <summary>Server time when answering.</summary>
        public long ServerTimeMs { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteLong(ClientTimeMs);
            writer.WriteLong(ServerTimeMs);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            ClientTimeMs = reader.ReadLong();
            ServerTimeMs = reader.ReadLong();
        }
    }
}
