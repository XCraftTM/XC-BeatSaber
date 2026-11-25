#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: the room has a new code.</summary>
    /// <remarks>
    /// Id: RoomCodeChanged · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#roomcodechanged
    /// </remarks>
    public sealed class RoomCodeChangedPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + ProtocolInfo.RoomCodeLength * 3;

        /// <inheritdoc />
        public PacketId Id => PacketId.RoomCodeChanged;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The new code.</summary>
        public string RoomCode { get; set; } = string.Empty;

        /// <inheritdoc />
        public void Write(XcWriter writer) => writer.WriteString(RoomCode, ProtocolInfo.RoomCodeLength);

        /// <inheritdoc />
        public void Read(XcReader reader, byte version) => RoomCode = reader.ReadString(ProtocolInfo.RoomCodeLength);
    }
}
