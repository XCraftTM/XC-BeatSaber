#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Host → server: immediately end the running round for everyone and return the room to the lobby.</summary>
    /// <remarks>
    /// Id: StopRound · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#stopround
    /// </remarks>
    public sealed class StopRoundPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 0;

        /// <inheritdoc />
        public PacketId Id => PacketId.StopRound;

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
