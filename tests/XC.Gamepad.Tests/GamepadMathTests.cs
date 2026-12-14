#nullable enable
using XC.Gamepad.Math;
using Xunit;

namespace XC.Gamepad.Tests
{
    public sealed class GamepadMathTests
    {
        [Fact]
        public void DeadzoneZeroesSmallInputsAndRescalesEdges()
        {
            Assert.Equal((0f, 0f), GamepadMath.ApplyRadialDeadzone(0.10f, 0.05f, 0.15f));

            (float xFull, float yFull) = GamepadMath.ApplyRadialDeadzone(1f, 0f, 0.2f);
            Assert.InRange(xFull, 0.999f, 1.001f);
            Assert.InRange(yFull, -0.001f, 0.001f);

            (float xMid, float yMid) = GamepadMath.ApplyRadialDeadzone(0.6f, 0f, 0.2f);
            Assert.InRange(xMid, 0.499f, 0.501f);
            Assert.Equal(0f, yMid);

            // Diagonal exceeding unit circle is clamped to unit magnitude
            (float dx, float dy) = GamepadMath.ApplyRadialDeadzone(1f, 1f, 0.15f);
            float mag = (float)System.Math.Sqrt(dx * dx + dy * dy);
            Assert.InRange(mag, 0.999f, 1.001f);
        }

        [Fact]
        public void ThumbAndTriggerNormalizationHandlesExtremes()
        {
            Assert.Equal(-1f, GamepadMath.NormalizeThumbAxis(short.MinValue));
            Assert.Equal(1f, GamepadMath.NormalizeThumbAxis(short.MaxValue));
            Assert.Equal(0f, GamepadMath.NormalizeThumbAxis(0));

            Assert.Equal(0f, GamepadMath.NormalizeTrigger(0));
            Assert.Equal(0f, GamepadMath.NormalizeTrigger(15));
            Assert.Equal(1f, GamepadMath.NormalizeTrigger(255));
        }

        [Fact]
        public void TriggerHeadOffsetLeansAndCrouchesSmoothly()
        {
            (float lx, float ly) = GamepadMath.ComputeTriggerHeadOffset(1f, 0f);
            Assert.Equal(-GamepadMath.MaxLeanOffsetX, lx, 4);
            Assert.Equal(0f, ly, 4);

            (float rx, float ry) = GamepadMath.ComputeTriggerHeadOffset(0f, 1f);
            Assert.Equal(GamepadMath.MaxLeanOffsetX, rx, 4);
            Assert.Equal(0f, ry, 4);

            (float cx, float cy) = GamepadMath.ComputeTriggerHeadOffset(1f, 1f);
            Assert.Equal(0f, cx, 4);
            Assert.Equal(-GamepadMath.MaxCrouchOffsetY, cy, 4);
        }

        [Fact]
        public void TimingAccuracyScoreRewardsOnTimeCuts()
        {
            Assert.Equal(15, GamepadMath.ComputeTimingAccuracyScore(0f));
            Assert.Equal(15, GamepadMath.ComputeTimingAccuracyScore(-0.015f));
            Assert.Equal(15, GamepadMath.ComputeTimingAccuracyScore(0.015f));
            Assert.Equal(0, GamepadMath.ComputeTimingAccuracyScore(0.120f));
            Assert.Equal(0, GamepadMath.ComputeTimingAccuracyScore(-0.200f));

            int mid = GamepadMath.ComputeTimingAccuracyScore(0.0675f);
            Assert.InRange(mid, 7, 8);

            Assert.Equal(1f, GamepadMath.ComputeTimingSwingRating(0.010f));
            Assert.Equal(1f, GamepadMath.ComputeTimingSwingRating(0.045f, isAnyDirectionNote: true));
            Assert.Equal(0.8f, GamepadMath.ComputeTimingSwingRating(0.010f, isAnyDirectionNote: false, triggersEnabled: false), 4);
            Assert.Equal(0f, GamepadMath.ComputeTimingSwingRating(0.250f));
        }

        [Fact]
        public void CharacteristicSuffixHelpersRoundTrip()
        {
            string built = GamepadMath.BuildGamepadSerializedName("Standard");
            Assert.Equal("Standard-XC_Gamepad", built);
            Assert.Equal(built, GamepadMath.BuildGamepadSerializedName(built));
            Assert.True(GamepadMath.IsGamepadCharacteristicName(built));
            Assert.False(GamepadMath.IsGamepadCharacteristicName("Standard"));

            Assert.True(GamepadMath.TryStripGamepadSuffix(built, out string stripped));
            Assert.Equal("Standard", stripped);

            Assert.False(GamepadMath.TryStripGamepadSuffix("OneSaber", out string untouched));
            Assert.Equal("OneSaber", untouched);
        }

        [Theory]
        // Gamepad on normal VR characteristic: ALWAYS blocked regardless of toggle
        [InlineData(true, false, false, true)]
        [InlineData(true, false, true, true)]
        // Gamepad on -XC_Gamepad: blocked unless explicitly enabled for testing
        [InlineData(true, true, false, true)]
        [InlineData(true, true, true, false)]
        // VR headset on -XC_Gamepad: ALWAYS blocked so VR never pollutes gamepad boards
        [InlineData(false, true, false, true)]
        [InlineData(false, true, true, true)]
        // VR headset on normal VR characteristic: never interfered with
        [InlineData(false, false, false, false)]
        [InlineData(false, false, true, false)]
        public void ScoreSubmissionPolicyNeverLeaksAcrossModes(
            bool isGamepadActive,
            bool isGamepadChar,
            bool allowCustomUpload,
            bool expectedBlocked)
        {
            Assert.Equal(
                expectedBlocked,
                GamepadMath.ShouldBlockScoreSubmission(isGamepadActive, isGamepadChar, allowCustomUpload));
        }

        [Fact]
        public void XInputMotorSpeedClampsSafely()
        {
            Assert.Equal((ushort)0, GamepadMath.ToXInputMotorSpeed(0f, 1f));
            Assert.Equal((ushort)0, GamepadMath.ToXInputMotorSpeed(1f, 0f));
            Assert.Equal(ushort.MaxValue, GamepadMath.ToXInputMotorSpeed(1f, 1f));
            Assert.Equal(ushort.MaxValue, GamepadMath.ToXInputMotorSpeed(2.5f, 1.5f));
        }

        [Fact]
        public void NoteApproachWeightRampsSmoothlyAsNoteApproaches()
        {
            float far = GamepadMath.ComputeNoteApproachWeight(25f);
            float mid = GamepadMath.ComputeNoteApproachWeight(10f);
            float near = GamepadMath.ComputeNoteApproachWeight(2f);
            float hit = GamepadMath.ComputeNoteApproachWeight(0f);

            Assert.True(far < 0.05f);
            Assert.True(far < mid && mid < near && near < hit);
            Assert.InRange(hit, 1.15f, 1.25f);

            Assert.Equal(0f, GamepadMath.SmoothLerpFactor(0f, 0.016f));
            Assert.Equal(0f, GamepadMath.SmoothLerpFactor(10f, 0f));
            Assert.InRange(GamepadMath.SmoothLerpFactor(10f, 0.016f), 0.14f, 0.16f);
        }

        [Fact]
        public void RotationSmoothTimeAndCutPlaneCompensationBehaveSmoothly()
        {
            float slow = GamepadMath.ComputeRotationSmoothTime(5f);
            float mid = GamepadMath.ComputeRotationSmoothTime(14f);
            float fast = GamepadMath.ComputeRotationSmoothTime(45f);

            Assert.True(slow > mid && mid > fast);
            Assert.InRange(mid, 0.06f, 0.075f);
            Assert.InRange(fast, 0.02f, 0.025f);

            // Cutting right at the 1.0 m blade midpoint on an 18 m/s note (~55.6 ms before z=0) yields ~0 deviation
            float centered = GamepadMath.CompensateCutTimeDeviation(1.0f / 18f, 1.0f, 18f);
            Assert.InRange(centered, -0.001f, 0.001f);
            Assert.Equal(1f, GamepadMath.ComputeTimingSwingRating(centered));

            // Invalid note speed leaves deviation untouched
            Assert.Equal(0.05f, GamepadMath.CompensateCutTimeDeviation(0.05f, 1.0f, 0f));
        }
    }
}
