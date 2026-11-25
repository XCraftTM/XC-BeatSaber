#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: a player's current suggestion (empty = none).</summary>
    /// <remarks>Id: PlayerSuggestion · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#playersuggestion</remarks>
    public sealed class PlayerSuggestionPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + Suggestion.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerSuggestion;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Whose suggestion.</summary>
        public int PlayerId { get; set; }

        /// <summary>The suggestion.</summary>
        public Suggestion Suggestion { get; set; } = new Suggestion();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            Suggestion.Write(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            Suggestion = Suggestion.Read(reader);
        }
    }
}
