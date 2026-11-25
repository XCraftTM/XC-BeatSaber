#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Client → server: Final result of the sender. The server ignores PlayerId/PlayerName in it and fills them itself.</summary>
    /// <remarks>
    /// Id: LevelFinished · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#levelfinished
    /// </remarks>
    public sealed class LevelFinishedPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = PlayerResult.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.LevelFinished;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Final result.</summary>
        public PlayerResult Result { get; set; } = new PlayerResult();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            Result.Write(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Result = PlayerResult.Read(reader);
        }
    }
}
