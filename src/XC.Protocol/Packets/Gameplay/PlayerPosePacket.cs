#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Server → clients: another player's pose, relayed.</summary>
    /// <remarks>Id: PlayerPose · Version: 1 · Channel: Sequenced · Docs: docs/protocol.md#playerpose</remarks>
    public sealed class PlayerPosePacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + PlayerPose.SizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerPose;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.Sequenced;

        /// <summary>Whose pose.</summary>
        public int PlayerId { get; set; }

        /// <summary>The pose.</summary>
        public PlayerPose Pose { get; set; } = new PlayerPose();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            Pose.Write(writer);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            Pose = PlayerPose.Read(reader);
        }
    }
}
