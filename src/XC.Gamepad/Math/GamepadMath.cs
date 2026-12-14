#nullable enable
using System;

namespace XC.Gamepad.Math
{
    /// <summary>
    /// Pure deterministic math and policy helpers for XC.Gamepad (no Unity or Beat Saber dependencies,
    /// so every formula is directly covered by offline unit tests).
    /// </summary>
    public static class GamepadMath
    {
        /// <summary>Suffix appended to custom BeatmapCharacteristicSO serialized names for XC Gamepad mode.</summary>
        public const string CharacteristicSuffix = "-XC_Gamepad";

        /// <summary>Maximum lean offset along X (meters) when holding LT or RT.</summary>
        public const float MaxLeanOffsetX = 0.65f;

        /// <summary>Maximum crouch drop along Y (meters) when holding both LT and RT.</summary>
        public const float MaxCrouchOffsetY = 0.55f;

        /// <summary>
        /// Applies a radial deadzone to a raw normalized stick vector (<c>-1..1</c> per axis)
        /// and smoothly rescales the remaining range back to <c>[0, 1]</c>.
        /// </summary>
        public static (float X, float Y) ApplyRadialDeadzone(float rawX, float rawY, float deadzone)
        {
            float dz = Clamp(deadzone, 0f, 0.95f);
            float magnitude = (float)System.Math.Sqrt(rawX * rawX + rawY * rawY);
            if (magnitude <= dz || magnitude <= 1e-6f)
            {
                return (0f, 0f);
            }

            float clampedMag = System.Math.Min(1f, magnitude);
            float scaledMag = (clampedMag - dz) / (1f - dz);
            float factor = scaledMag / magnitude;
            return (Clamp(rawX * factor, -1f, 1f), Clamp(rawY * factor, -1f, 1f));
        }

        /// <summary>
        /// Converts raw XInput signed 16-bit stick value (<c>-32768..32767</c>) to <c>[-1, 1]</c>.
        /// </summary>
        public static float NormalizeThumbAxis(short raw)
        {
            if (raw == short.MinValue)
            {
                return -1f;
            }

            return Clamp(raw / 32767f, -1f, 1f);
        }

        /// <summary>
        /// Converts raw XInput unsigned byte trigger (<c>0..255</c>) to <c>[0, 1]</c> with a small threshold.
        /// </summary>
        public static float NormalizeTrigger(byte raw, byte threshold = 15)
        {
            if (raw <= threshold)
            {
                return 0f;
            }

            return Clamp((raw - threshold) / (float)(255 - threshold), 0f, 1f);
        }

        /// <summary>
        /// Computes horizontal lean (<c>OffsetX</c>) and crouch (<c>OffsetY</c>) from left and right triggers.
        /// Holding one trigger leans toward that side; holding both triggers blends smoothly into crouching.
        /// </summary>
        public static (float OffsetX, float OffsetY) ComputeTriggerHeadOffset(float leftTrigger, float rightTrigger)
        {
            float lt = Clamp(leftTrigger, 0f, 1f);
            float rt = Clamp(rightTrigger, 0f, 1f);
            float offsetX = (rt - lt) * MaxLeanOffsetX;
            float crouchAmount = System.Math.Min(lt, rt);
            float offsetY = -crouchAmount * MaxCrouchOffsetY;
            return (offsetX, offsetY);
        }

        /// <summary>
        /// Computes a fair timing-based accuracy score (<c>0..maxCenterScore</c>) from a cut's
        /// <paramref name="timeDeviationSeconds"/> relative to the exact beat time.
        /// Cuts within <c>15 ms</c> earn full accuracy; cuts at or beyond <c>120 ms</c> earn 0.
        /// </summary>
        public static int ComputeTimingAccuracyScore(float timeDeviationSeconds, int maxCenterScore = 15)
        {
            if (maxCenterScore <= 0)
            {
                return 0;
            }

            float absDev = System.Math.Abs(timeDeviationSeconds);
            const float PerfectWindow = 0.015f;
            const float MaxWindow = 0.120f;
            if (absDev <= PerfectWindow)
            {
                return maxCenterScore;
            }

            if (absDev >= MaxWindow)
            {
                return 0;
            }

            float t = 1f - (absDev - PerfectWindow) / (MaxWindow - PerfectWindow);
            return (int)System.Math.Round(t * maxCenterScore, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// Computes a normalized timing-based swing rating (<c>0..1</c>) written directly to
        /// <c>SaberSwingRatingCounter._beforeCutRating</c> and <c>_afterCutRating</c> (Controllable formula),
        /// so Beat Saber's <c>CutScoreBuffer</c> AND BeatLeader's <c>.bsor</c> replay recorder compute the exact same score.
        /// </summary>
        public static float ComputeTimingSwingRating(
            float timeDeviationSeconds,
            bool isAnyDirectionNote = false,
            bool triggersEnabled = true)
        {
            float perfectWindow = isAnyDirectionNote ? 0.050f : 0.025f;
            float excess = System.Math.Max(0f, System.Math.Abs(timeDeviationSeconds) - perfectWindow);
            float rating = 1f - Clamp(excess / 0.175f, 0f, 1f);
            if (!triggersEnabled)
            {
                rating *= 0.8f;
            }

            return Clamp(rating, 0f, 1f);
        }

        /// <summary>
        /// Converts a timing deviation into Beat Saber's equivalent <c>cutDistanceToCenter</c> (<c>0..0.3m</c>)
        /// so <c>CutScoreBuffer</c> naturally computes the timing-based center-distance score.
        /// </summary>
        public static float TimingDeviationToCutDistance(float timeDeviationSeconds)
        {
            float absDev = System.Math.Abs(timeDeviationSeconds);
            const float PerfectWindow = 0.015f;
            const float MaxWindow = 0.120f;
            if (absDev <= PerfectWindow)
            {
                return 0f;
            }

            float normalized = Clamp((absDev - PerfectWindow) / (MaxWindow - PerfectWindow), 0f, 1f);
            return normalized * 0.3f;
        }

        /// <summary>Builds the XC Gamepad custom characteristic serialized name (e.g. <c>Standard-XC_Gamepad</c>).</summary>
        public static string BuildGamepadSerializedName(string baseSerializedName)
        {
            if (string.IsNullOrWhiteSpace(baseSerializedName))
            {
                return "Standard" + CharacteristicSuffix;
            }

            return IsGamepadCharacteristicName(baseSerializedName)
                ? baseSerializedName
                : baseSerializedName + CharacteristicSuffix;
        }

        /// <summary>Returns true if <paramref name="serializedName"/> is an XC Gamepad custom characteristic.</summary>
        public static bool IsGamepadCharacteristicName(string? serializedName) =>
            !string.IsNullOrEmpty(serializedName)
            && serializedName!.EndsWith(CharacteristicSuffix, StringComparison.Ordinal);

        /// <summary>Strips <see cref="CharacteristicSuffix"/> if present.</summary>
        public static bool TryStripGamepadSuffix(string? serializedName, out string baseSerializedName)
        {
            if (IsGamepadCharacteristicName(serializedName))
            {
                baseSerializedName = serializedName!.Substring(0, serializedName.Length - CharacteristicSuffix.Length);
                return true;
            }

            baseSerializedName = serializedName ?? string.Empty;
            return false;
        }

        /// <summary>
        /// Decides whether score submission MUST be disabled for a play session.
        /// - Gamepad active on any standard (non-<c>-XC_Gamepad</c>) characteristic: ALWAYS blocked.
        /// - VR headset on a <c>-XC_Gamepad</c> characteristic: ALWAYS blocked.
        /// - Gamepad active on <c>-XC_Gamepad</c>: allowed ONLY when <paramref name="allowCustomLeaderboardUpload"/> is true.
        /// - VR headset on standard characteristic: allowed (XC.Gamepad does not interfere).
        /// </summary>
        public static bool ShouldBlockScoreSubmission(
            bool isGamepadActive,
            bool isGamepadCharacteristic,
            bool allowCustomLeaderboardUpload)
        {
            if (isGamepadActive)
            {
                return !(isGamepadCharacteristic && allowCustomLeaderboardUpload);
            }

            return isGamepadCharacteristic;
        }

        /// <summary>Scales a normalized haptic intensity (<c>0..1</c>) to an XInput motor speed (<c>0..65535</c>).</summary>
        public static ushort ToXInputMotorSpeed(float strength, float globalScale)
        {
            float scaled = Clamp(strength, 0f, 1f) * Clamp(globalScale, 0f, 1f);
            return (ushort)System.Math.Round(scaled * ushort.MaxValue);
        }

        /// <summary>
        /// Computes a silky cubic distance-weighted approach factor for an upcoming note at forward distance
        /// <paramref name="noteForwardZ"/> (meters). Starts ultra-gently when notes spawn far away (~30m)
        /// and glides smoothly into the cut plane (~1.18x) without ever snapping or teleporting.
        /// </summary>
        public static float ComputeNoteApproachWeight(float noteForwardZ)
        {
            float normalized = Clamp(1f - noteForwardZ / 30f, 0f, 1f);
            return 0.03f + 1.15f * normalized * normalized * normalized;
        }

        /// <summary>
        /// Frame-rate-independent exponential smoothing factor <c>1 - exp(-rate * dt)</c> clamped to <c>[0, 1]</c>.
        /// </summary>
        public static float SmoothLerpFactor(float rate, float deltaTime)
        {
            if (rate <= 0f || deltaTime <= 0f)
            {
                return 0f;
            }

            return Clamp(1f - (float)System.Math.Exp(-rate * deltaTime), 0f, 1f);
        }

        /// <summary>
        /// Converts the user-facing <c>SaberRotationSpeed</c> slider (<c>5..45</c>; lower = smoother S-curve,
        /// higher = snappier) into a critically-damped <c>SmoothDamp</c> time constant in seconds.
        /// At default <c>14</c>, <c>smoothTime ≈ 0.068 s</c> so full vertical/horizontal swings sweep smoothly
        /// through the cube at peak angular speed and follow through cleanly past Beat Saber's 100°/60° arc.
        /// </summary>
        public static float ComputeRotationSmoothTime(float rotationSpeed)
        {
            float clamped = Clamp(rotationSpeed, 5f, 45f);
            return Clamp(0.95f / clamped, 0.020f, 0.160f);
        }

        /// <summary>
        /// Compensates Beat Saber's raw <c>NoteCutInfo.timeDeviation</c> for the forward cut-plane Z offset
        /// (since a 1 m blade held ahead of the player physically cuts an incoming note before it reaches z = 0).
        /// </summary>
        public static float CompensateCutTimeDeviation(float rawTimeDeviation, float idealCutPlaneZ, float noteSpeedZ)
        {
            if (idealCutPlaneZ <= 0f || noteSpeedZ <= 1f)
            {
                return rawTimeDeviation;
            }

            float expectedLeadSeconds = Clamp(idealCutPlaneZ / noteSpeedZ, 0f, 0.11f);
            return rawTimeDeviation - expectedLeadSeconds;
        }

        /// <summary>Clamps <paramref name="value"/> to <c>[min, max]</c>.</summary>
        public static float Clamp(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);
    }
}
