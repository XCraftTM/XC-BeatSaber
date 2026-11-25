#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → client: the shared map can be downloaded (GET /maps/{hash}) or nobody can share it.</summary>
    /// <remarks>Id: MapShareStatus · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#map-weitergabe</remarks>
    public sealed class MapShareStatusPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + RequestMapSharePacket.MaxHashLength * 3 + 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.MapShareStatus;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Map hash.</summary>
        public string Hash { get; set; } = string.Empty;

        /// <summary>True: ready on the server. False: nobody in the room can share it.</summary>
        public bool Available { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteString(Hash, RequestMapSharePacket.MaxHashLength);
            writer.WriteBool(Available);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Hash = reader.ReadString(RequestMapSharePacket.MaxHashLength);
            Available = reader.ReadBool();
        }
    }
}
