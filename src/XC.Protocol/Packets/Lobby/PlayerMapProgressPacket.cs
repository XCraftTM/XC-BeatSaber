#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: a player's map download progress (shown in the player list).</summary>
    /// <remarks>Id: PlayerMapProgress · Version: 1 · Channel: Sequenced · Docs: docs/protocol.md#mapprogress--playermapprogress</remarks>
    public sealed class PlayerMapProgressPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerMapProgress;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.Sequenced;

        /// <summary>The player.</summary>
        public int PlayerId { get; set; }

        /// <summary>Percent 0–100.</summary>
        public byte Percent { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            writer.WriteByte(Percent);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            Percent = reader.ReadByte();
        }
    }
}
