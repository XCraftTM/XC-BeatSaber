#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>Avatar poses (Phase 5) are relayed to the others, invalid ones are dropped.</summary>
    public sealed class PoseTests
    {
        [Fact]
        public void Pose_IsRelayedToOthersOnly_InAnyPhase()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(3);
            var pose = new PlayerPose { Head = new[] { 0f, 1.7f, 0f, 0f, 0f, 0f, 1f } };

            f.Send(2, new PoseUpdatePacket { Pose = pose });

            Assert.Equal(1.7f, f.Sink.LastTo<PlayerPosePacket>(1).Pose.Head[1]);
            Assert.Equal(2, f.Sink.LastTo<PlayerPosePacket>(3).PlayerId);
            Assert.Empty(f.Sink.To<PlayerPosePacket>(2));
        }

        [Fact]
        public void InvalidPose_IsDroppedSilently()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.Send(2, new PoseUpdatePacket { Pose = new PlayerPose { Head = new[] { 999f, 0f, 0f, 0f, 0f, 0f, 1f } } });

            Assert.Empty(f.Sink.To<PlayerPosePacket>(1));
            Assert.Empty(f.ErrorsTo(2));
        }
    }
}
