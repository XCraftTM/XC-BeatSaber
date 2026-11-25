#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: a player's avatar look.</summary>
    /// <remarks>Id: PlayerAvatarLook · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#playeravatarlook</remarks>
    public sealed class PlayerAvatarLookPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + AvatarLook.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerAvatarLook;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Whose look.</summary>
        public int PlayerId { get; set; }

        /// <summary>The look.</summary>
        public AvatarLook Look { get; set; } = new AvatarLook();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            Look.Write(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            Look = AvatarLook.Read(reader);
        }
    }
}
