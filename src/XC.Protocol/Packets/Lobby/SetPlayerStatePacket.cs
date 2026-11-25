#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Client → server: The client's wish for its own lobby state. The server may refuse ready (e.g. map missing).</summary>
    /// <remarks>
    /// Id: SetPlayerState · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#setplayerstate
    /// </remarks>
    public sealed class SetPlayerStatePacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 1 + 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.SetPlayerState;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Wants to be ready.</summary>
        public bool IsReady { get; set; }

        /// <summary>Local availability of the selected level.</summary>
        public MapAvailability MapAvailability { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteBool(IsReady);
            writer.WriteByte((byte)MapAvailability);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            IsReady = reader.ReadBool();
            MapAvailability = reader.ReadEnum<MapAvailability>();
        }
    }
}
