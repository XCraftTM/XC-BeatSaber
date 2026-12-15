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

        [Fact]
        public void VerticalTwoBlockStackAimsAtMidpointRegardlessOfSpawnOrder()
        {
            // Two blocks top-to-bottom (Down arrow): Top (y=1.90) + Upper (y=1.40) at x=-0.30
            var topBlock = new GamepadNoteTarget(10.0f, -0.30f, 1.90f, 3.0f, 0f, -1f, true, false);
            var upperBlock = new GamepadNoteTarget(10.0f, -0.30f, 1.40f, 3.0f, 0f, -1f, true, false);

            // Spawn order A: top first, upper second
            GamepadAutoAimResult orderA = GamepadMath.ComputeClusterAutoTarget(
                new[] { topBlock, upperBlock }, null, -0.42f, 1.15f, noteAimOffset: 0.05f);
            // Spawn order B: upper first, top second
            GamepadAutoAimResult orderB = GamepadMath.ComputeClusterAutoTarget(
                new[] { upperBlock, topBlock }, null, -0.42f, 1.15f, noteAimOffset: 0.05f);

            Assert.True(orderA.IsMultiBlockCluster);
            Assert.True(orderA.LockClusterUntilCleared);
            Assert.Equal(-0.30f, orderA.TargetX, 3);
            Assert.Equal(orderA.TargetX, orderB.TargetX, 4);
            Assert.Equal(orderA.TargetY, orderB.TargetY, 4);
            // Midpoint (1.65) + gentle upward entry bias (+0.035) = 1.685
            Assert.InRange(orderA.TargetY, 1.67f, 1.70f);
        }

        [Fact]
        public void VerticalUpStackTowerWindowAndDiagonalDoubleCenterCleanly()
        {
            // Upward 2-block stack: Base (0.85) + Upper (1.40) pointing Up (0, +1)
            var upStack = new[]
            {
                new GamepadNoteTarget(5.0f, 0.30f, 0.85f, 2.5f, 0f, 1f, true, false),
                new GamepadNoteTarget(5.0f, 0.30f, 1.40f, 2.5f, 0f, 1f, true, false),
            };
            GamepadAutoAimResult upRes = GamepadMath.ComputeClusterAutoTarget(upStack, null, 0.42f, 1.15f, 0.05f);
            Assert.Equal(0.30f, upRes.TargetX, 3);
            // Midpoint (1.125) - gentle entry bias (0.035) = 1.09
            Assert.InRange(upRes.TargetY, 1.08f, 1.11f);

            // 3-block vertical tower (Base 0.85 + Upper 1.40 + Top 1.95) pointing Down
            var tower = new[]
            {
                new GamepadNoteTarget(6.0f, -0.30f, 0.85f, 2.5f, 0f, -1f, true, false),
                new GamepadNoteTarget(6.0f, -0.30f, 1.40f, 2.5f, 0f, -1f, true, false),
                new GamepadNoteTarget(6.0f, -0.30f, 1.95f, 2.5f, 0f, -1f, true, false),
            };
            GamepadAutoAimResult towerRes = GamepadMath.ComputeClusterAutoTarget(tower, null, -0.30f, 1.15f, 0.05f);
            Assert.InRange(towerRes.TargetY, 1.42f, 1.45f);

            // 2-block vertical window (Top 1.95 + Base 0.85, empty Upper)
            var window = new[]
            {
                new GamepadNoteTarget(7.0f, 0.30f, 1.95f, 2.5f, 0f, -1f, true, false),
                new GamepadNoteTarget(7.0f, 0.30f, 0.85f, 2.5f, 0f, -1f, true, false),
            };
            GamepadAutoAimResult windowRes = GamepadMath.ComputeClusterAutoTarget(window, null, 0.30f, 1.15f, 0.05f);
            Assert.InRange(windowRes.TargetY, 1.42f, 1.45f);

            // 2-block diagonal window: (-0.90, 1.95) + (-0.30, 0.85) pointing DownRight
            float invSqrt2 = 0.70710678f;
            var diag = new[]
            {
                new GamepadNoteTarget(8.0f, -0.90f, 1.95f, 2.5f, invSqrt2, -invSqrt2, true, true),
                new GamepadNoteTarget(8.0f, -0.30f, 0.85f, 2.5f, invSqrt2, -invSqrt2, true, true),
            };
            GamepadAutoAimResult diagRes = GamepadMath.ComputeClusterAutoTarget(diag, null, -0.42f, 1.15f, 0.05f);
            Assert.InRange(diagRes.TargetX, -0.63f, -0.59f);
            Assert.InRange(diagRes.TargetY, 1.41f, 1.44f);
        }

        [Fact]
        public void WideSplitChordPicksNearestBlockAndSlidersLeadIntoFollowNote()
        {
            // Wide split double: col 0 (-0.90) & col 3 (+0.90), both Down -> 1.80m perpendicular span!
            var wide = new[]
            {
                new GamepadNoteTarget(9.0f, -0.90f, 1.40f, 2.5f, 0f, -1f, true, false),
                new GamepadNoteTarget(9.0f, 0.90f, 1.40f, 2.5f, 0f, -1f, true, false),
            };
            // Current hand near left (-0.70) -> picks left note instead of empty center (0.0)
            GamepadAutoAimResult wideRes = GamepadMath.ComputeClusterAutoTarget(wide, null, -0.70f, 1.40f, 0.05f);
            Assert.Equal(-0.90f, wideRes.TargetX, 3);
            Assert.Equal(1.45f, wideRes.TargetY, 3);

            // Inline 2-note sequential slider: head at (0.30, 1.90) Down -> tail 0.05s later at (0.30, 0.85)
            var head = new GamepadNoteTarget(12.00f, 0.30f, 1.90f, 2.5f, 0f, -1f, true, false);
            var tail = new GamepadNoteTarget(12.05f, 0.30f, 0.85f, 3.4f, 0f, -1f, true, false);
            GamepadAutoAimResult sliderRes = GamepadMath.ComputeClusterAutoTarget(new[] { head }, tail, 0.30f, 1.40f, 0.05f);
            Assert.True(sliderRes.IsUrgentFollowThrough);
            // Head (1.90) shifted 22% toward tail (0.85) = 1.669, plus approach offset (+0.05) = 1.719
            Assert.InRange(sliderRes.TargetY, 1.70f, 1.74f);
        }

        [Fact]
        public void AutoPosGlideRateAndCappedStepAreSilkyAndNeverOvershoot()
        {
            float far = GamepadMath.ComputeAutoPosGlideRate(1.50f, 1.0f, isUrgentPattern: false);
            float mid = GamepadMath.ComputeAutoPosGlideRate(0.55f, 1.0f, isUrgentPattern: false);
            float near = GamepadMath.ComputeAutoPosGlideRate(0.10f, 1.0f, isUrgentPattern: false);
            float urgent = GamepadMath.ComputeAutoPosGlideRate(0.10f, 1.0f, isUrgentPattern: true);

            Assert.True(far < mid && mid < near && near < urgent);
            Assert.InRange(far, 2.0f, 2.5f);
            Assert.InRange(near, 11.0f, 12.0f);

            // Hard velocity cap prevents teleporting on large sudden jumps
            (float nx, float ny) = GamepadMath.StepSmoothCappedPosition(
                currentX: -0.90f, currentY: 0.85f,
                targetX: 0.90f, targetY: 1.95f,
                glideRate: 18f, maxMetersPerSecond: 8.5f, deltaTime: 0.016f);
            float moved = (float)System.Math.Sqrt((nx + 0.90f) * (nx + 0.90f) + (ny - 0.85f) * (ny - 0.85f));
            Assert.InRange(moved, 0.130f, 0.137f); // <= 8.5 * 0.016 = 0.136 m

            // Zero overshoot when already close to target
            (float cx, float cy) = GamepadMath.StepSmoothCappedPosition(
                currentX: 0.25f, currentY: 1.38f,
                targetX: 0.30f, targetY: 1.40f,
                glideRate: 12f, maxMetersPerSecond: 8.5f, deltaTime: 0.016f);
            Assert.InRange(cx, 0.25f, 0.30f);
            Assert.InRange(cy, 1.38f, 1.40f);
        }
    }
}
