#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Host → server (request), server → clients (confirmed): Level selection. Resets everybody's ready state and map availability.</summary>
    /// <remarks>
    /// Id: SelectLevel · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#selectlevel
    /// </remarks>
    public sealed class SelectLevelPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = LevelSelection.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.SelectLevel;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The selected level.</summary>
        public LevelSelection Selection { get; set; } = new LevelSelection();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            Selection.Write(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Selection = LevelSelection.Read(reader);
        }
    }
}
