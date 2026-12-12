#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Host → server: Ban a player from the room so they cannot rejoin.</summary>
    /// <remarks>
    /// Id: BanPlayer · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#banplayer
    /// </remarks>
    public sealed class BanPlayerPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4;

        /// <inheritdoc />
        public PacketId Id => PacketId.BanPlayer;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Player to ban.</summary>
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
