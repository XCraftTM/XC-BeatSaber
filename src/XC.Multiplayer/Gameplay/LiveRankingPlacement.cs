#nullable enable
using UnityEngine;
using XC.Multiplayer.Config;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>Pose of the floating live ranking panel for each <see cref="LiveRankingPosition"/>.</summary>
    /// <remarks>
    /// Centre of the panel in metres and its rotation in degrees, in platform space; the same values
    /// as <c>liveRankingPose</c> in the Quest client (<c>quest/xc-multiplayer</c>). The ranking is
    /// written from the panel's top-left corner, so the poses place that text, not the panel:
    /// "Left"/"Right" put it just outside the game's HUD columns (about 25 degrees off-centre), the
    /// far ones another 9 degrees out, "Top" above the lanes. All are turned towards the player.
    /// </remarks>
    internal static class LiveRankingPlacement
    {
        private static readonly Vector3 FarLeftPositionM = new Vector3(-2.4f, 1.6f, 3.0f);
        private const float FarLeftYawDeg = -35f;
        private static readonly Vector3 LeftPositionM = new Vector3(-1.75f, 1.6f, 3.1f);
        private const float LeftYawDeg = -29f;
        private static readonly Vector3 RightPositionM = new Vector3(2.4f, 1.6f, 3.0f);
        private const float RightYawDeg = 35f;
        private static readonly Vector3 FarRightPositionM = new Vector3(2.8f, 1.6f, 2.6f);
        private const float FarRightYawDeg = 47f;
        private static readonly Vector3 TopPositionM = new Vector3(0.2f, 2.65f, 3.6f);
        private const float TopPitchDeg = -15f;

        /// <summary>Position of the panel's centre.</summary>
        public static Vector3 PositionOf(LiveRankingPosition position)
        {
            switch (position)
            {
                case LiveRankingPosition.Left: return LeftPositionM;
                case LiveRankingPosition.Right: return RightPositionM;
                case LiveRankingPosition.FarRight: return FarRightPositionM;
                case LiveRankingPosition.Top: return TopPositionM;
                default: return FarLeftPositionM;
            }
        }

        /// <summary>Rotation that turns the panel towards the player.</summary>
        public static Quaternion RotationOf(LiveRankingPosition position)
        {
            switch (position)
            {
                case LiveRankingPosition.Left: return Quaternion.Euler(0f, LeftYawDeg, 0f);
                case LiveRankingPosition.Right: return Quaternion.Euler(0f, RightYawDeg, 0f);
                case LiveRankingPosition.FarRight: return Quaternion.Euler(0f, FarRightYawDeg, 0f);
                case LiveRankingPosition.Top: return Quaternion.Euler(TopPitchDeg, 0f, 0f);
                default: return Quaternion.Euler(0f, FarLeftYawDeg, 0f);
            }
        }
    }
}
