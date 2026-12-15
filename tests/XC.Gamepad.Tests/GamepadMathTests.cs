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
        public void TouchHandTrackerLocksLeftAndRightAcrossCrossovers()
        {
            var tracker = new TouchHandTracker();

            // Frame 1: Left finger touches left side (0.2), Right finger touches right side (0.8)
            tracker.Update(
                new[]
                {
                    new TouchContact(10, 0.2f, 0.5f, 0.2f, 0.5f, 0f, 0f, beganThisFrame: true, endedThisFrame: false),
                    new TouchContact(20, 0.8f, 0.5f, 0.8f, 0.5f, 0f, 0f, beganThisFrame: true, endedThisFrame: false),
                },
                out bool hasL, out TouchContact left,
                out bool hasR, out TouchContact right,
                out bool pauseDown);

            Assert.True(hasL && hasR);
            Assert.Equal(10, left.Id);
            Assert.Equal(20, right.Id);
            Assert.False(pauseDown);

            // Frame 2: Crossover! Finger 10 crosses to right (0.75), finger 20 crosses to left (0.25) -> locks MUST hold!
            tracker.Update(
                new[]
                {
                    new TouchContact(10, 0.75f, 0.6f, 0.2f, 0.5f, 0.55f, 0.1f, beganThisFrame: false, endedThisFrame: false),
                    new TouchContact(20, 0.25f, 0.4f, 0.8f, 0.5f, -0.55f, -0.1f, beganThisFrame: false, endedThisFrame: false),
                },
                out hasL, out left,
                out hasR, out right,
                out pauseDown);

            Assert.True(hasL && hasR);
            Assert.Equal(10, left.Id);
            Assert.Equal(20, right.Id);
            Assert.False(pauseDown);

            // Frame 3: Left finger lifts -> Left hand releases, Right stays locked
            tracker.Update(
                new[]
                {
                    new TouchContact(10, 0.75f, 0.6f, 0.2f, 0.5f, 0f, 0f, beganThisFrame: false, endedThisFrame: true),
                    new TouchContact(20, 0.30f, 0.4f, 0.8f, 0.5f, 0.05f, 0f, beganThisFrame: false, endedThisFrame: false),
                },
                out hasL, out _,
                out hasR, out right,
                out pauseDown);

            Assert.False(hasL);
            Assert.True(hasR);
            Assert.Equal(20, right.Id);
            Assert.Null(tracker.LeftPointerId);
            Assert.Equal(20, tracker.RightPointerId);
        }

        [Fact]
        public void TouchHandTrackerAssignsSecondSameSideFingerToFreeHandAndDetectsThreeFingerPause()
        {
            var tracker = new TouchHandTracker();

            // Two fingers both touch the left half -> first claims Left, second falls back to Right
            tracker.Update(
                new[]
                {
                    new TouchContact(1, 0.2f, 0.5f, 0.2f, 0.5f, 0f, 0f, true, false),
                    new TouchContact(2, 0.35f, 0.5f, 0.35f, 0.5f, 0f, 0f, true, false),
                },
                out bool hasL, out TouchContact left,
                out bool hasR, out TouchContact right,
                out bool pauseDown);

            Assert.True(hasL && hasR);
            Assert.Equal(1, left.Id);
            Assert.Equal(2, right.Id);
            Assert.False(pauseDown);

            // 3rd finger touches down -> triggers pause on that frame only
            tracker.Update(
                new[]
                {
                    new TouchContact(1, 0.2f, 0.5f, 0.2f, 0.5f, 0f, 0f, false, false),
                    new TouchContact(2, 0.35f, 0.5f, 0.35f, 0.5f, 0f, 0f, false, false),
                    new TouchContact(3, 0.5f, 0.8f, 0.5f, 0.8f, 0f, 0f, true, false),
                },
                out _, out _, out _, out _, out pauseDown);
            Assert.True(pauseDown);

            // Next frame with all 3 still held (none began) -> does NOT re-fire pause
            tracker.Update(
                new[]
                {
                    new TouchContact(1, 0.2f, 0.5f, 0.2f, 0.5f, 0f, 0f, false, false),
                    new TouchContact(2, 0.35f, 0.5f, 0.35f, 0.5f, 0f, 0f, false, false),
                    new TouchContact(3, 0.5f, 0.8f, 0.5f, 0.8f, 0f, 0f, false, false),
                },
                out _, out _, out _, out _, out pauseDown);
            Assert.False(pauseDown);
        }

        [Fact]
        public void TouchPlayfieldMappingAndSwipeAimBehavePredictably()
        {
            (float cx, float cy) = GamepadMath.MapTouchToPlayfieldXY(0.5f, 0.5f);
            Assert.InRange(cx, -0.001f, 0.001f);
            Assert.InRange(cy, 1.34f, 1.36f);

            (float lx, float by) = GamepadMath.MapTouchToPlayfieldXY(-0.5f, -0.5f);
            Assert.Equal(-1.35f, lx, 3);
            Assert.Equal(0.65f, by, 3);

            // Stationary finger -> no swipe
            (bool swiped, _, _) = GamepadMath.ComputeTouchSwipeAim(0.0005f, 0f, 0.016f);
            Assert.False(swiped);

            // Fast downward swipe -> strong negative AimY
            (bool downSwiped, float ax, float ay) = GamepadMath.ComputeTouchSwipeAim(0f, -0.05f, 0.016f, sensitivity: 1.0f);
            Assert.True(downSwiped);
            Assert.InRange(ax, -0.001f, 0.001f);
            Assert.InRange(ay, -1f, -0.95f);
        }
    }
}
