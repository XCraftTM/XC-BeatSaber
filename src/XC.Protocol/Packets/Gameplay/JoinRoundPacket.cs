#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Client → server: join the running round mid-song (feature #6).</summary>
    /// <remarks>
    /// Id: JoinRound · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#joinround
    /// The server answers with LoadLevel (to the joiner) and, once the joiner reported
    /// LevelLoaded, a LevelStart with the unchanged start time and the new participant
    /// list (to everybody). The joiner starts at the current song position.
    /// </remarks>
    public sealed class JoinRoundPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 0;

        /// <inheritdoc />
        public PacketId Id => PacketId.JoinRound;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
        }
    }
}
