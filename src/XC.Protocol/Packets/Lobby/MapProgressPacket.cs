#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Client → server: download progress of the selected map (0–100 %).</summary>
    /// <remarks>Id: MapProgress · Version: 1 · Channel: Sequenced (only the newest counts) · Docs: docs/protocol.md#mapprogress--playermapprogress</remarks>
    public sealed class MapProgressPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.MapProgress;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.Sequenced;

        /// <summary>Percent 0–100 (larger values are clamped by the server).</summary>
        public byte Percent { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer) => writer.WriteByte(Percent);

        /// <inheritdoc />
        public void Read(XcReader reader, byte version) => Percent = reader.ReadByte();
    }
}
