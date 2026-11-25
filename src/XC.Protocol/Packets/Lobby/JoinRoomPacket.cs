#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Client → server: Join a room by its code. Rooms are created via REST (POST /rooms).</summary>
    /// <remarks>
    /// Id: JoinRoom · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#joinroom
    /// </remarks>
    public sealed class JoinRoomPacket : IXcPacket
    {
        /// <summary>Maximum length of <see cref="HostKey"/>.</summary>
        public const int MaxHostKeyLength = 64;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + ProtocolInfo.RoomCodeLength * 3 + 2 + MaxHostKeyLength * 3;

        /// <inheritdoc />
        public PacketId Id => PacketId.JoinRoom;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Room code, case-insensitive.</summary>
        public string RoomCode { get; set; } = string.Empty;

        /// <summary>Secret returned by POST /rooms. Whoever presents it becomes host. Empty for normal players.</summary>
        public string HostKey { get; set; } = string.Empty;

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteString(RoomCode, ProtocolInfo.RoomCodeLength);
            writer.WriteString(HostKey, MaxHostKeyLength);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            RoomCode = reader.ReadString(ProtocolInfo.RoomCodeLength);
            HostKey = reader.ReadString(MaxHostKeyLength);
        }
    }
}
