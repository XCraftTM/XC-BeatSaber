#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: A player joined the room.</summary>
    /// <remarks>
    /// Id: PlayerJoined · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#playerjoined
    /// </remarks>
    public sealed class PlayerJoinedPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = RoomPlayer.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerJoined;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The new player.</summary>
        public RoomPlayer Player { get; set; } = new RoomPlayer();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            Player.Write(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Player = RoomPlayer.Read(reader);
        }
    }
}
