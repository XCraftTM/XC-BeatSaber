#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Client → server: BeatSaver does not have this map; please get it from a player who has it.</summary>
    /// <remarks>Id: RequestMapShare · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#map-weitergabe</remarks>
    public sealed class RequestMapSharePacket : IXcPacket
    {
        /// <summary>Longest map hash (SongCore SHA-1 hex is 40).</summary>
        public const int MaxHashLength = 64;

        /// <summary>Longest upload token.</summary>
        public const int MaxTokenLength = 64;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + MaxHashLength * 3;

        /// <inheritdoc />
        public PacketId Id => PacketId.RequestMapShare;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Map hash (SongCore hash, upper case hex).</summary>
        public string Hash { get; set; } = string.Empty;

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteString(Hash, MaxHashLength);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Hash = reader.ReadString(MaxHashLength);
        }
    }
}
