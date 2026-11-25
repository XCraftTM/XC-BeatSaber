#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: this player now chooses the level (song selection modes).</summary>
    /// <remarks>
    /// Id: PickerChanged · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#pickerchanged
    /// </remarks>
    public sealed class PickerChangedPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4;

        /// <inheritdoc />
        public PacketId Id => PacketId.PickerChanged;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The picker.</summary>
        public int PlayerId { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer) => writer.WriteInt(PlayerId);

        /// <inheritdoc />
        public void Read(XcReader reader, byte version) => PlayerId = reader.ReadInt();
    }
}
