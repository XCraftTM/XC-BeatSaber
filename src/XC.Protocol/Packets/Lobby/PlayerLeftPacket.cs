#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: A player left the room.</summary>
    /// <remarks>
    /// Id: PlayerLeft · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#playerleft
    /// </remarks>
    public sealed class PlayerLeftPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerLeft;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Who left.</summary>
        public int PlayerId { get; set; }

        /// <summary>Why.</summary>
        public PlayerLeftReason Reason { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            writer.WriteByte((byte)Reason);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            Reason = reader.ReadEnum<PlayerLeftReason>();
        }
    }
}
