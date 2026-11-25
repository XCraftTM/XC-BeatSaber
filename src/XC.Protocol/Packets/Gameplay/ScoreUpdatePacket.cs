#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Client → server: Live score of the sender (≈2–5 Hz).</summary>
    /// <remarks>
    /// Id: ScoreUpdate · Version: 1 · Channel: Sequenced · Docs: docs/protocol.md#scoreupdate
    /// </remarks>
    public sealed class ScoreUpdatePacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = ScoreSnapshot.SizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.ScoreUpdate;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.Sequenced;

        /// <summary>Current score.</summary>
        public ScoreSnapshot Score { get; set; } = new ScoreSnapshot();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            Score.Write(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Score = ScoreSnapshot.Read(reader);
        }
    }
}
