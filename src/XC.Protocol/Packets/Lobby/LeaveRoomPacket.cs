#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Client → server: Leave the current room (the connection stays open).</summary>
    /// <remarks>
    /// Id: LeaveRoom · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#leaveroom
    /// </remarks>
    public sealed class LeaveRoomPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 0;

        /// <inheritdoc />
        public PacketId Id => PacketId.LeaveRoom;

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
