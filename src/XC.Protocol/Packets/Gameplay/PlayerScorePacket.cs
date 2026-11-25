#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Server → clients: Live score of another player, relayed by the server.</summary>
    /// <remarks>
    /// Id: PlayerScore · Version: 1 · Channel: Sequenced · Docs: docs/protocol.md#playerscore
    /// </remarks>
    public sealed class PlayerScorePacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + ScoreSnapshot.SizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerScore;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.Sequenced;

        /// <summary>Whose score.</summary>
        public int PlayerId { get; set; }

        /// <summary>The score.</summary>
        public ScoreSnapshot Score { get; set; } = new ScoreSnapshot();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            Score.Write(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            Score = ScoreSnapshot.Read(reader);
        }
    }
}
