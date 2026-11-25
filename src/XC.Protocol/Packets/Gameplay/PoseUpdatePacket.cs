#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Client → server: own head/hand pose (≈30 Hz, Phase 5 avatars).</summary>
    /// <remarks>Id: PoseUpdate · Version: 1 · Channel: Sequenced · Docs: docs/protocol.md#poseupdate</remarks>
    public sealed class PoseUpdatePacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = PlayerPose.SizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.PoseUpdate;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.Sequenced;

        /// <summary>The pose.</summary>
        public PlayerPose Pose { get; set; } = new PlayerPose();

        /// <inheritdoc />
        public void Write(XcWriter writer) => Pose.Write(writer);

        /// <inheritdoc />
        public void Read(XcReader reader, byte version) => Pose = PlayerPose.Read(reader);
    }
}
