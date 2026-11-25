#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: start progress of the room (waiting for maps, countdown) or stopped.</summary>
    /// <remarks>
    /// Id: RoomCountdown · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#roomcountdown
    /// </remarks>
    public sealed class RoomCountdownPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 1 + 8;

        /// <inheritdoc />
        public PacketId Id => PacketId.RoomCountdown;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Current stage; <see cref="StartStage.None"/> = stopped/cancelled.</summary>
        public StartStage Stage { get; set; }

        /// <summary>Server time the stage ends (map deadline or start), 0 if none.</summary>
        public long EndServerMs { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteByte((byte)Stage);
            writer.WriteLong(EndServerMs);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Stage = reader.ReadEnum<StartStage>();
            EndServerMs = reader.ReadLong();
        }
    }
}
