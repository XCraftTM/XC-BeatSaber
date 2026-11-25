#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Client → server: the sender's suggestion for the host (replaces the previous one).</summary>
    /// <remarks>Id: Suggest · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#suggest</remarks>
    public sealed class SuggestPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = Suggestion.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.Suggest;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The suggestion; empty clears it.</summary>
        public Suggestion Suggestion { get; set; } = new Suggestion();

        /// <inheritdoc />
        public void Write(XcWriter writer) => Suggestion.Write(writer);

        /// <inheritdoc />
        public void Read(XcReader reader, byte version) => Suggestion = Suggestion.Read(reader);
    }
}
