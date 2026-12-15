#nullable enable
using System;
using System.Collections.Generic;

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

        /// <summary>
        /// Projects a normalized screen touch coordinate (<c>u: 0=left..1=right</c>, <c>v: 0=bottom..1=top</c>)
        /// directly onto Beat Saber's 4x3 note playfield (<c>X: -1.35..1.35m</c>, <c>Y: 0.65..2.05m</c>).
        /// Used as a deterministic fallback when a desktop camera ray intersection is unavailable.
        /// </summary>
        public static (float X, float Y) MapTouchToPlayfieldXY(float u, float v)
        {
            float cu = Clamp(u, 0f, 1f);
            float cv = Clamp(v, 0f, 1f);
            float x = (cu - 0.5f) * 2.70f;
            float y = 0.65f + cv * 1.40f;
            return (x, y);
        }

        /// <summary>
        /// Converts a per-frame finger delta (<paramref name="deltaU"/>, <paramref name="deltaV"/>) into a
        /// normalized <c>[-1, 1]</c> saber swing aim vector, ignoring sub-threshold jitter and finger lift frames.
        /// Returns <c>HasSwipe = false</c> when the finger is stationary or below <paramref name="minSpeed"/>.
        /// </summary>
        public static (bool HasSwipe, float AimX, float AimY) ComputeTouchSwipeAim(
            float deltaU,
            float deltaV,
            float deltaTime,
            float sensitivity = 1.0f,
            float minSpeed = 0.35f)
        {
            if (deltaTime <= 1e-5f)
            {
                return (false, 0f, 0f);
            }

            float sens = Clamp(sensitivity, 0.25f, 3.0f);
            float vx = (deltaU / deltaTime) * sens;
            float vy = (deltaV / deltaTime) * sens;
            float speed = (float)System.Math.Sqrt(vx * vx + vy * vy);
            if (speed < minSpeed)
            {
                return (false, 0f, 0f);
            }

            // Reach full circular swing rim (magnitude 1.0) at a brisk natural swipe speed (~1.6 screen-widths/sec).
            float mag = Clamp((speed - minSpeed) / 1.25f + 0.55f, 0.55f, 1f);
            return (true, Clamp((vx / speed) * mag, -1f, 1f), Clamp((vy / speed) * mag, -1f, 1f));
        }

        /// <summary>Clamps <paramref name="value"/> to <c>[min, max]</c>.</summary>
        public static float Clamp(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);
    }

    /// <summary>
    /// Normalized single-frame touch contact (<c>U: 0=left..1=right</c>, <c>V: 0=bottom..1=top</c>).
    /// Pure value type shared between Win32 <c>WM_POINTER</c>, Unity InputSystem, and offline unit tests.
    /// </summary>
    public readonly struct TouchContact
    {
        /// <summary>Creates a normalized touch contact snapshot for one finger.</summary>
        public TouchContact(
            int id,
            float u,
            float v,
            float startU,
            float startV,
            float deltaU,
            float deltaV,
            bool beganThisFrame,
            bool endedThisFrame)
        {
            Id = id;
            U = GamepadMath.Clamp(u, 0f, 1f);
            V = GamepadMath.Clamp(v, 0f, 1f);
            StartU = GamepadMath.Clamp(startU, 0f, 1f);
            StartV = GamepadMath.Clamp(startV, 0f, 1f);
            DeltaU = deltaU;
            DeltaV = deltaV;
            BeganThisFrame = beganThisFrame;
            EndedThisFrame = endedThisFrame;
        }

        /// <summary>Platform-assigned unique touch pointer identifier.</summary>
        public int Id { get; }

        /// <summary>Current normalized horizontal coordinate (<c>0</c> = left, <c>1</c> = right).</summary>
        public float U { get; }

        /// <summary>Current normalized vertical coordinate (<c>0</c> = bottom, <c>1</c> = top).</summary>
        public float V { get; }

        /// <summary>Normalized horizontal touchdown coordinate.</summary>
        public float StartU { get; }

        /// <summary>Normalized vertical touchdown coordinate.</summary>
        public float StartV { get; }

        /// <summary>Horizontal movement since the previous frame in normalized screen units.</summary>
        public float DeltaU { get; }

        /// <summary>Vertical movement since the previous frame in normalized screen units.</summary>
        public float DeltaV { get; }

        /// <summary>True only on the frame this finger touched down.</summary>
        public bool BeganThisFrame { get; }

        /// <summary>True only on the frame this finger was lifted or cancelled.</summary>
        public bool EndedThisFrame { get; }

        /// <summary>True while this finger is currently touching the screen.</summary>
        public bool IsActive => !EndedThisFrame;
    }

    /// <summary>
    /// Deterministic 2-finger hand assignment tracker for multi-touch Beat Saber play.
    /// Locks each touching finger to the Left (Red) or Right (Blue) saber based on its touchdown side
    /// so crossovers keep their original saber until the finger is lifted, and detects 3-finger pause taps.
    /// </summary>
    public sealed class TouchHandTracker
    {
        private int? _leftId;
        private int? _rightId;

        /// <summary>Currently locked left-hand (Red saber) pointer ID, if any.</summary>
        public int? LeftPointerId => _leftId;

        /// <summary>Currently locked right-hand (Blue saber) pointer ID, if any.</summary>
        public int? RightPointerId => _rightId;

        /// <summary>Clears both hand locks (e.g. on scene transition or pause).</summary>
        public void Reset()
        {
            _leftId = null;
            _rightId = null;
        }

        /// <summary>
        /// Assigns active contacts to Left/Right hands and reports whether a 3-finger pause gesture fired this frame.
        /// </summary>
        public void Update(
            IReadOnlyList<TouchContact> contacts,
            out bool hasLeft,
            out TouchContact left,
            out bool hasRight,
            out TouchContact right,
            out bool threeFingerPauseDown)
        {
            hasLeft = false;
            left = default;
            hasRight = false;
            right = default;
            threeFingerPauseDown = false;

            if (contacts == null || contacts.Count == 0)
            {
                _leftId = null;
                _rightId = null;
                return;
            }

            // 1. Preserve existing locks for fingers that are still active this frame.
            bool leftStillPresent = false;
            bool rightStillPresent = false;
            int activeCount = 0;
            bool anyBegan = false;

            for (int i = 0; i < contacts.Count; i++)
            {
                TouchContact c = contacts[i];
                if (!c.IsActive)
                {
                    if (_leftId.HasValue && _leftId.Value == c.Id)
                    {
                        _leftId = null;
                    }

                    if (_rightId.HasValue && _rightId.Value == c.Id)
                    {
                        _rightId = null;
                    }

                    continue;
                }

                activeCount++;
                if (c.BeganThisFrame)
                {
                    anyBegan = true;
                }

                if (_leftId.HasValue && _leftId.Value == c.Id)
                {
                    leftStillPresent = true;
                    hasLeft = true;
                    left = c;
                }
                else if (_rightId.HasValue && _rightId.Value == c.Id)
                {
                    rightStillPresent = true;
                    hasRight = true;
                    right = c;
                }
            }

            if (!leftStillPresent)
            {
                _leftId = null;
            }

            if (!rightStillPresent)
            {
                _rightId = null;
            }

            // 2. Assign newly arrived (or unassigned) active fingers by touchdown half, with crossover fallback.
            for (int i = 0; i < contacts.Count; i++)
            {
                TouchContact c = contacts[i];
                if (!c.IsActive)
                {
                    continue;
                }

                if ((_leftId.HasValue && _leftId.Value == c.Id) || (_rightId.HasValue && _rightId.Value == c.Id))
                {
                    continue;
                }

                bool preferLeft = c.StartU < 0.5f;
                if (preferLeft)
                {
                    if (!_leftId.HasValue)
                    {
                        _leftId = c.Id;
                        hasLeft = true;
                        left = c;
                    }
                    else if (!_rightId.HasValue)
                    {
                        _rightId = c.Id;
                        hasRight = true;
                        right = c;
                    }
                }
                else
                {
                    if (!_rightId.HasValue)
                    {
                        _rightId = c.Id;
                        hasRight = true;
                        right = c;
                    }
                    else if (!_leftId.HasValue)
                    {
                        _leftId = c.Id;
                        hasLeft = true;
                        left = c;
                    }
                }
            }

            threeFingerPauseDown = activeCount >= 3 && anyBegan;
        }
    }
}
