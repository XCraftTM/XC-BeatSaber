#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Host → server: Remove a player from the room.</summary>
    /// <remarks>
    /// Id: KickPlayer · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#kickplayer
    /// </remarks>
    public sealed class KickPlayerPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4;

        /// <inheritdoc />
        public PacketId Id => PacketId.KickPlayer;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Player to kick.</summary>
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
