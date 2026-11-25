#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: Authoritative lobby state of one player.</summary>
    /// <remarks>
    /// Id: PlayerStateChanged · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#playerstatechanged
    /// </remarks>
    public sealed class PlayerStateChangedPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + 1 + 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerStateChanged;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Whose state changed.</summary>
        public int PlayerId { get; set; }

        /// <summary>Ready state.</summary>
        public bool IsReady { get; set; }

        /// <summary>Map availability.</summary>
        public MapAvailability MapAvailability { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            writer.WriteBool(IsReady);
            writer.WriteByte((byte)MapAvailability);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            IsReady = reader.ReadBool();
            MapAvailability = reader.ReadEnum<MapAvailability>();
        }
    }
}
