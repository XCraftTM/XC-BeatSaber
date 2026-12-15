#nullable enable
using UnityEngine;
using XC.Multiplayer.Config;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Computes the exact world/platform pose (position, rotation, scale, alignment) of the built-in
    /// live scoreboard from a <see cref="LiveRankingPosition"/> preset plus relative X/Y/Z, tilt, and scale offsets.
    /// Matches <c>liveRankingPose</c> in the Quest client (<c>quest/xc-multiplayer</c>) 1:1.
    /// </summary>
    internal static class LiveRankingPlacement
    {
        public const float MinOffsetX = -2.50f;
        public const float MaxOffsetX = 2.50f;
        public const float MinOffsetY = -2.00f;
        public const float MaxOffsetY = 2.00f;
        public const float MinOffsetZ = -2.00f;
        public const float MaxOffsetZ = 3.00f;
        public const float MinTiltDeg = -45f;
        public const float MaxTiltDeg = 45f;
        public const float MinScale = 0.50f;
        public const float MaxScale = 1.60f;
        public const float FloorMinY = 0.04f;

        /// <summary>All presets in UI selection order.</summary>
        public static readonly LiveRankingPosition[] OrderedPresets =
        {
            LiveRankingPosition.FarLeft,
            LiveRankingPosition.Left,
            LiveRankingPosition.Right,
            LiveRankingPosition.FarRight,
            LiveRankingPosition.Top,
            LiveRankingPosition.TopLeft,
            LiveRankingPosition.TopRight,
            LiveRankingPosition.BottomLeft,
            LiveRankingPosition.BottomRight,
            LiveRankingPosition.BelowCombo,
            LiveRankingPosition.BelowMultiplier,
            LiveRankingPosition.Floor,
            LiveRankingPosition.FloorLeft,
            LiveRankingPosition.FloorRight,
            LiveRankingPosition.Off,
        };

        /// <summary>Human-readable label for each preset (matching <see cref="OrderedPresets"/>).</summary>
        public static readonly string[] PresetLabels =
        {
            "Far left",
            "Left",
            "Right",
            "Far right",
            "Top",
            "Top left",
            "Top right",
            "Bottom left",
            "Bottom right",
            "Below combo",
            "Below multiplier",
            "Floor",
            "Floor left",
            "Floor right",
            "Hidden",
        };

        /// <summary>True when <paramref name="position"/> places the scoreboard on the floor.</summary>
        public static bool IsFloorPreset(LiveRankingPosition position) =>
            position == LiveRankingPosition.Floor
            || position == LiveRankingPosition.FloorLeft
            || position == LiveRankingPosition.FloorRight;

        /// <summary>True when text should be centered horizontally on the panel (center-aligned Top / Floor presets).</summary>
        public static bool IsCenteredPreset(LiveRankingPosition position) =>
            position == LiveRankingPosition.Top || IsFloorPreset(position);

        /// <summary>Base position (metres, platform space) for a preset before relative offsets.</summary>
        public static Vector3 PositionOf(LiveRankingPosition position)
        {
            switch (position)
            {
                case LiveRankingPosition.Left: return new Vector3(-1.75f, 1.60f, 3.10f);
                case LiveRankingPosition.Right: return new Vector3(2.40f, 1.60f, 3.00f);
                case LiveRankingPosition.FarRight: return new Vector3(2.80f, 1.60f, 2.60f);
                case LiveRankingPosition.Top: return new Vector3(0.00f, 2.65f, 3.60f);
                case LiveRankingPosition.TopLeft: return new Vector3(-1.75f, 2.45f, 3.30f);
                case LiveRankingPosition.TopRight: return new Vector3(1.95f, 2.45f, 3.30f);
                case LiveRankingPosition.BottomLeft: return new Vector3(-1.75f, 0.80f, 3.00f);
                case LiveRankingPosition.BottomRight: return new Vector3(1.95f, 0.80f, 3.00f);
                case LiveRankingPosition.BelowCombo: return new Vector3(-2.05f, 0.95f, 3.20f);
                case LiveRankingPosition.BelowMultiplier: return new Vector3(2.15f, 0.95f, 3.20f);
                case LiveRankingPosition.Floor: return new Vector3(0.00f, 0.08f, 2.85f);
                case LiveRankingPosition.FloorLeft: return new Vector3(-1.55f, 0.08f, 2.85f);
                case LiveRankingPosition.FloorRight: return new Vector3(1.55f, 0.08f, 2.85f);
                default: return new Vector3(-2.40f, 1.60f, 3.00f);
            }
        }

        /// <summary>Base Euler pitch/yaw (degrees) for a preset before relative tilt.</summary>
        public static Vector2 PitchYawOf(LiveRankingPosition position)
        {
            switch (position)
            {
                case LiveRankingPosition.Left: return new Vector2(0f, -29f);
                case LiveRankingPosition.Right: return new Vector2(0f, 35f);
                case LiveRankingPosition.FarRight: return new Vector2(0f, 47f);
                case LiveRankingPosition.Top: return new Vector2(-15f, 0f);
                case LiveRankingPosition.TopLeft: return new Vector2(-14f, -26f);
                case LiveRankingPosition.TopRight: return new Vector2(-14f, 28f);
                case LiveRankingPosition.BottomLeft: return new Vector2(12f, -28f);
                case LiveRankingPosition.BottomRight: return new Vector2(12f, 30f);
                case LiveRankingPosition.BelowCombo: return new Vector2(8f, -30f);
                case LiveRankingPosition.BelowMultiplier: return new Vector2(8f, 30f);
                case LiveRankingPosition.Floor: return new Vector2(78f, 0f);
                case LiveRankingPosition.FloorLeft: return new Vector2(75f, -24f);
                case LiveRankingPosition.FloorRight: return new Vector2(75f, 24f);
                default: return new Vector2(0f, -35f);
            }
        }

        /// <summary>Base rotation for a preset before relative tilt.</summary>
        public static Quaternion RotationOf(LiveRankingPosition position)
        {
            Vector2 py = PitchYawOf(position);
            return Quaternion.Euler(py.x, py.y, 0f);
        }

        /// <summary>
        /// Computes final position, rotation, and uniform scale after applying the player's relative offsets.
        /// For Floor presets, vertical Y is clamped above the floor plane so it never clips underneath.
        /// </summary>
        public static (Vector3 Position, Quaternion Rotation, float Scale) Resolve(MultiplayerConfig cfg)
        {
            LiveRankingPosition preset = cfg.LiveRankingPosition;
            Vector3 basePos = PositionOf(preset);
            Vector2 basePy = PitchYawOf(preset);

            float ox = Mathf.Clamp(cfg.LiveRankingOffsetX, MinOffsetX, MaxOffsetX);
            float oy = Mathf.Clamp(cfg.LiveRankingOffsetY, MinOffsetY, MaxOffsetY);
            float oz = Mathf.Clamp(cfg.LiveRankingOffsetZ, MinOffsetZ, MaxOffsetZ);
            float tilt = Mathf.Clamp(cfg.LiveRankingTiltDeg, MinTiltDeg, MaxTiltDeg);
            float scale = Mathf.Clamp(cfg.LiveRankingScale <= 0.01f ? 1.0f : cfg.LiveRankingScale, MinScale, MaxScale);

            Vector3 pos = new Vector3(
                basePos.x + ox,
                basePos.y + oy,
                Mathf.Max(0.75f, basePos.z + oz));
            if (IsFloorPreset(preset) && pos.y < FloorMinY)
            {
                pos.y = FloorMinY;
            }

            float pitch = Mathf.Clamp(basePy.x + tilt, -65f, 90f);
            Quaternion rot = Quaternion.Euler(pitch, basePy.y, 0f);
            return (pos, rot, scale);
        }
    }
}
