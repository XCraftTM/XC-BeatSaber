#nullable enable
using System;
using System.Collections.Generic;

namespace XC.Gamepad.Math
{
    /// <summary>
    /// Snapshot of an upcoming uncut note in local track coordinates for deterministic auto-positioning.
    /// </summary>
    public readonly struct GamepadNoteTarget
    {
        /// <summary>Creates a note target snapshot in local track space.</summary>
        public GamepadNoteTarget(
            float time,
            float x,
            float y,
            float z,
            float cutDirX,
            float cutDirY,
            bool hasCutDirection,
            bool isDiagonal,
            bool isChainHead = false,
            bool isChainElement = false)
        {
            Time = time;
            X = x;
            Y = y;
            Z = z;
            CutDirX = cutDirX;
            CutDirY = cutDirY;
            HasCutDirection = hasCutDirection;
            IsDiagonal = isDiagonal;
            IsChainHead = isChainHead;
            IsChainElement = isChainElement;
        }

        /// <summary>Beat time of the note in seconds.</summary>
        public float Time { get; }

        /// <summary>Horizontal cut-plane position in local track meters.</summary>
        public float X { get; }

        /// <summary>Vertical cut-plane apex height in local track meters.</summary>
        public float Y { get; }

        /// <summary>Current forward distance to the player in local track meters.</summary>
        public float Z { get; }

        /// <summary>Normalized X component of the cut arrow direction.</summary>
        public float CutDirX { get; }

        /// <summary>Normalized Y component of the cut arrow direction.</summary>
        public float CutDirY { get; }

        /// <summary>True when the note has an explicit directional arrow (not Any/Dot/None).</summary>
        public bool HasCutDirection { get; }

        /// <summary>True when the note's cut arrow is diagonal.</summary>
        public bool IsDiagonal { get; }

        /// <summary>True when the note is the head of a burst slider (chain).</summary>
        public bool IsChainHead { get; }

        /// <summary>True when the note is a burst slider (chain) link element.</summary>
        public bool IsChainElement { get; }
    }

    /// <summary>Result of multi-block / pattern auto-position targeting for one hand.</summary>
    public readonly struct GamepadAutoAimResult
    {
        /// <summary>Creates an auto-aim targeting result.</summary>
        public GamepadAutoAimResult(
            float targetX,
            float targetY,
            bool isMultiBlockCluster,
            bool isUrgentFollowThrough,
            bool lockClusterUntilCleared = false)
        {
            TargetX = targetX;
            TargetY = targetY;
            IsMultiBlockCluster = isMultiBlockCluster;
            IsUrgentFollowThrough = isUrgentFollowThrough;
            LockClusterUntilCleared = lockClusterUntilCleared;
        }

        /// <summary>Target horizontal pivot X in local track meters.</summary>
        public float TargetX { get; }

        /// <summary>Target vertical pivot Y in local track meters.</summary>
        public float TargetY { get; }

        /// <summary>True when two or more simultaneous notes formed this cluster.</summary>
        public bool IsMultiBlockCluster { get; }

        /// <summary>True when a wide split, chain, or inline slider benefits from slightly brisker tracking.</summary>
        public bool IsUrgentFollowThrough { get; }

        /// <summary>
        /// True when one single sweep covers all blocks in this beat cluster (stack/tower/window/double),
        /// so the saber should hold steady on the midpoint until the entire beat cluster is cleared
        /// instead of jumping mid-swing after the first block is cut.
        /// </summary>
        public bool LockClusterUntilCleared { get; }
    }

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
        /// Computes the optimal XY auto-position target for one hand from all simultaneous notes
        /// in the upcoming beat cluster (<c>|dt| &lt;= 18 ms</c>) plus an optional immediate follow-up
        /// note (chain link or inline slider within <c>95 ms</c>).
        /// <list type="bullet">
        ///   <item>Single note: aims at exact cut-plane XY, biased opposite the cut arrow by <paramref name="noteAimOffset"/>.</item>
        ///   <item>Vertical stack / tower / window / diagonal double / inline double: aims at the geometric
        ///         bounding midpoint of the cluster with a gentle entry bias so a single natural stick sweep
        ///         slices through every block cleanly without snapping mid-swing.</item>
        ///   <item>Wide perpendicular split double (&gt; 0.72 m perpendicular to the cut axis): targets the best
        ///         first block (entry order or nearest to current hand) and flags urgent follow-through.</item>
        ///   <item>Chain head / inline 2-note slider: subtly leads (22%) into the next link/note so the sweep
        ///         flows directly through the slider/chain.</item>
        /// </list>
        /// </summary>
        public static GamepadAutoAimResult ComputeClusterAutoTarget(
            IReadOnlyList<GamepadNoteTarget> clusterNotes,
            GamepadNoteTarget? followNote,
            float currentAutoX,
            float currentAutoY,
            float noteAimOffset)
        {
            if (clusterNotes == null || clusterNotes.Count == 0)
            {
                return new GamepadAutoAimResult(currentAutoX, currentAutoY, isMultiBlockCluster: false, isUrgentFollowThrough: false);
            }

            float clampedOffset = Clamp(noteAimOffset, 0f, 0.40f);

            if (clusterNotes.Count == 1)
            {
                GamepadNoteTarget n = clusterNotes[0];
                float tx = n.X;
                float ty = n.Y;
                bool urgent = n.IsChainElement;

                if (followNote.HasValue)
                {
                    GamepadNoteTarget next = followNote.Value;
                    float dtFollow = next.Time - n.Time;
                    if (dtFollow > 0.001f && dtFollow <= 0.095f)
                    {
                        float dx = next.X - n.X;
                        float dy = next.Y - n.Y;
                        float dist = (float)System.Math.Sqrt(dx * dx + dy * dy);
                        bool isChainPair = n.IsChainHead || next.IsChainElement;
                        bool isInlineSlider = !isChainPair
                            && dist > 0.05f
                            && dist <= 1.25f
                            && (!n.HasCutDirection || (dx * n.CutDirX + dy * n.CutDirY) > dist * 0.25f);

                        if (isChainPair || isInlineSlider)
                        {
                            // Gently bias ~20% toward the next link/slider tail so one continuous sweep catches both.
                            float blend = isChainPair ? 0.18f : 0.22f;
                            tx += dx * blend;
                            ty += dy * blend;
                            urgent = true;
                        }
                    }
                }

                if (!n.IsChainElement && n.HasCutDirection && clampedOffset > 0.001f)
                {
                    float approach = n.IsDiagonal ? clampedOffset * 0.80f : clampedOffset;
                    tx -= n.CutDirX * approach;
                    ty -= n.CutDirY * approach;
                }

                return new GamepadAutoAimResult(tx, ty, isMultiBlockCluster: false, isUrgentFollowThrough: urgent);
            }

            // Multi-block simultaneous cluster (vertical stacks, 3-block towers, windows, diagonal/horizontal doubles).
            // Determine dominant cut axis from arrowed notes in the cluster.
            float sumDirX = 0f;
            float sumDirY = 0f;
            bool anyArrow = false;
            bool anyDiagonal = false;
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;

            for (int i = 0; i < clusterNotes.Count; i++)
            {
                GamepadNoteTarget n = clusterNotes[i];
                if (n.X < minX) minX = n.X;
                if (n.X > maxX) maxX = n.X;
                if (n.Y < minY) minY = n.Y;
                if (n.Y > maxY) maxY = n.Y;

                if (n.HasCutDirection)
                {
                    sumDirX += n.CutDirX;
                    sumDirY += n.CutDirY;
                    anyArrow = true;
                    if (n.IsDiagonal) anyDiagonal = true;
                }
            }

            float dirX = 0f;
            float dirY = 0f;
            float dirLen = (float)System.Math.Sqrt(sumDirX * sumDirX + sumDirY * sumDirY);
            if (anyArrow && dirLen > 0.01f)
            {
                dirX = sumDirX / dirLen;
                dirY = sumDirY / dirLen;
            }
            else
            {
                // All dot notes (or opposing arrows): derive axis from the cluster's longest bounding vector.
                float bx = maxX - minX;
                float by = maxY - minY;
                float bLen = (float)System.Math.Sqrt(bx * bx + by * by);
                if (bLen > 0.01f)
                {
                    dirX = bx / bLen;
                    dirY = by / bLen;
                }
                else
                {
                    dirX = 0f;
                    dirY = -1f;
                }
            }

            // Project cluster onto cut axis (along) and perpendicular axis (perp).
            float minAlong = float.MaxValue;
            float maxAlong = float.MinValue;
            float minPerp = float.MaxValue;
            float maxPerp = float.MinValue;

            for (int i = 0; i < clusterNotes.Count; i++)
            {
                GamepadNoteTarget n = clusterNotes[i];
                float along = n.X * dirX + n.Y * dirY;
                float perp = -n.X * dirY + n.Y * dirX;
                if (along < minAlong) minAlong = along;
                if (along > maxAlong) maxAlong = along;
                if (perp < minPerp) minPerp = perp;
                if (perp > maxPerp) maxPerp = perp;
            }

            float spanAlong = maxAlong - minAlong;
            float spanPerp = maxPerp - minPerp;
            float diagSpan = (float)System.Math.Sqrt((maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY));

            // One single 1m saber sweep cleanly covers stacks, 3-towers, windows, diagonal doubles,
            // and adjacent side-by-side doubles (col spacing = 0.60m <= 0.72m).
            bool singleSweepCoversAll = (spanPerp <= 0.72f && spanAlong <= 1.45f) || diagSpan <= 1.25f;
            if (singleSweepCoversAll)
            {
                float midX = (minX + maxX) * 0.5f;
                float midY = (minY + maxY) * 0.5f;

                if (anyArrow && dirLen > 0.01f && clampedOffset > 0.001f)
                {
                    // Gentle entry bias toward the first block without pulling the exit block out of the blade arc.
                    float clusterApproach = System.Math.Min(clampedOffset, 0.035f);
                    if (anyDiagonal) clusterApproach *= 0.80f;
                    midX -= dirX * clusterApproach;
                    midY -= dirY * clusterApproach;
                }

                return new GamepadAutoAimResult(
                    midX,
                    midY,
                    isMultiBlockCluster: true,
                    isUrgentFollowThrough: false,
                    lockClusterUntilCleared: true);
            }

            // Wide split chord (> 0.72m perpendicular to cut): target the best first note cleanly.
            int bestIdx = 0;
            float bestScore = float.MaxValue;
            bool orderByEntry = anyArrow && dirLen > 0.01f && spanAlong > 0.25f;
            for (int i = 0; i < clusterNotes.Count; i++)
            {
                GamepadNoteTarget n = clusterNotes[i];
                float score = orderByEntry
                    ? (n.X * dirX + n.Y * dirY)
                    : ((n.X - currentAutoX) * (n.X - currentAutoX) + (n.Y - currentAutoY) * (n.Y - currentAutoY));
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            GamepadNoteTarget primary = clusterNotes[bestIdx];
            float px = primary.X;
            float py = primary.Y;
            if (!primary.IsChainElement && primary.HasCutDirection && clampedOffset > 0.001f)
            {
                float approach = primary.IsDiagonal ? clampedOffset * 0.80f : clampedOffset;
                px -= primary.CutDirX * approach;
                py -= primary.CutDirY * approach;
            }

            return new GamepadAutoAimResult(px, py, isMultiBlockCluster: true, isUrgentFollowThrough: true);
        }

        /// <summary>
        /// Computes a calm, progressive exponential glide rate (<c>1/s</c>) for saber auto-positioning.
        /// Recognizes upcoming notes as soon as they spawn so the saber glides smoothly early, ramps up
        /// cleanly as the note nears the cut plane ("kurz vor knapp"), and NEVER overshoots or teleports.
        /// </summary>
        public static float ComputeAutoPosGlideRate(
            float noteDtSeconds,
            float saberMovementSpeed,
            bool isUrgentPattern)
        {
            float speedMult = Clamp(saberMovementSpeed, 0.2f, 2.5f);
            float dt = Clamp(noteDtSeconds, 0f, 3.0f);

            // Smooth S-shaped ramp from gentle early anticipation (2.2/s at >= 1.2s out)
            // up to crisp arrival right before the cut plane (11.5/s at <= 0.10s out).
            float closeness = Clamp(1f - (dt - 0.10f) / 1.10f, 0f, 1f);
            float eased = closeness * closeness * (3f - 2f * closeness);
            float rate = 2.2f + 9.3f * eased;

            if (isUrgentPattern)
            {
                rate *= 1.35f;
            }

            return Clamp(rate * speedMult, 0.8f, 18.0f);
        }

        /// <summary>
        /// Advances a 2D position toward <paramref name="targetX"/>/<paramref name="targetY"/> using
        /// zero-overshoot exponential smoothing combined with a hard maximum linear speed cap
        /// (<paramref name="maxMetersPerSecond"/>) so sabers can never jump or teleport uncontrollably.
        /// </summary>
        public static (float X, float Y) StepSmoothCappedPosition(
            float currentX,
            float currentY,
            float targetX,
            float targetY,
            float glideRate,
            float maxMetersPerSecond,
            float deltaTime)
        {
            if (deltaTime <= 0f || glideRate <= 0f || maxMetersPerSecond <= 0f)
            {
                return (currentX, currentY);
            }

            float alpha = SmoothLerpFactor(glideRate, deltaTime);
            float stepX = (targetX - currentX) * alpha;
            float stepY = (targetY - currentY) * alpha;

            float maxStep = maxMetersPerSecond * deltaTime;
            float stepLenSq = stepX * stepX + stepY * stepY;
            if (stepLenSq > maxStep * maxStep)
            {
                float scale = maxStep / (float)System.Math.Sqrt(stepLenSq);
                stepX *= scale;
                stepY *= scale;
            }

            return (currentX + stepX, currentY + stepY);
        }

        /// <summary>Clamps <paramref name="value"/> to <c>[min, max]</c>.</summary>
        public static float Clamp(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);
    }
}
