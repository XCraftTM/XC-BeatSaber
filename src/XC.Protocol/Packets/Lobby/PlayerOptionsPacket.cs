#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: a player's own difficulty/modifiers (player list, spectators).</summary>
    /// <remarks>Id: PlayerOptions · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#setplayeroptions--playeroptions</remarks>
    public sealed class PlayerOptionsPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + PlayerOptions.SizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerOptions;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The player.</summary>
        public int PlayerId { get; set; }

        /// <summary>The options.</summary>
        public PlayerOptions Options { get; set; } = new PlayerOptions();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            Options.Write(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            Options = PlayerOptions.Read(reader);
        }
    }
}
