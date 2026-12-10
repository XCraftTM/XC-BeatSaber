#nullable enable
using XC.Protocol.Models;
using Xunit;

namespace XC.Protocol.Tests
{
    public sealed class PlayerPoseTests
    {
        [Fact]
        public void DefaultPose_IsValid() => Assert.True(new PlayerPose().IsValid());

        [Fact]
        public void FarAwayPosition_IsInvalid()
        {
            var pose = new PlayerPose { Head = new[] { 0f, 500f, 0f, 0f, 0f, 0f, 1f } };
            Assert.False(pose.IsValid());
        }

        [Fact]
        public void NonUnitRotation_IsInvalid()
        {
            var pose = new PlayerPose { LeftHand = new[] { 0f, 1f, 0f, 2f, 0f, 0f, 1f } };
            Assert.False(pose.IsValid());
        }

        [Fact]
        public void NaNOrInfinityPosition_IsInvalid()
        {
            var nanPose = new PlayerPose { Head = new[] { float.NaN, 1f, 0f, 0f, 0f, 0f, 1f } };
            var infPose = new PlayerPose { RightHand = new[] { float.PositiveInfinity, 1f, 0f, 0f, 0f, 0f, 1f } };
            Assert.False(nanPose.IsValid());
            Assert.False(infPose.IsValid());
        }
    }
}
