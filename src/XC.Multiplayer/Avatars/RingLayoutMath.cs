#nullable enable
using System;
using System.Collections.Generic;
using XC.Protocol.Models;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// Game-independent coordinate math for <see cref="RingLayout"/> so placement invariants
    /// can be unit-tested without Unity assemblies.
    /// </summary>
    internal static class RingLayoutMath
    {
        /// <summary>Lanes: neighbours stand this far apart (metres), side-by-side.</summary>
        public const float LanesSpacingMetres = 4.5f;

        /// <summary>Front: lateral start offset (metres) cleanly outside the left/right HUD counters.</summary>
        public const float FrontInnerXMetres = 5.8f;

        /// <summary>Front: lateral spacing (metres) between adjacent players on each side wing.</summary>
        public const float FrontStepXMetres = 2.7f;

        /// <summary>Front: forward depth (metres) of the innermost player beside each counter.</summary>
        public const float FrontBaseZMetres = 10.0f;

        /// <summary>Front: gentle quadratic curve pull-in (metres per slot²).</summary>
        public const float FrontCurveZMetres = 0.14f;

        /// <summary>Gallery: ring radius (metres); neighbours stand ~1.5 m behind, ~2.6 m beside.</summary>
        public const float GalleryRadiusMetres = 3f;

        /// <summary>Gallery: minimum number of slots on the small ring.</summary>
        public const int GalleryMinSlots = 6;

        private const double DegToRad = Math.PI / 180.0;
        private const double RadToDeg = 180.0 / Math.PI;

        /// <summary>
        /// Computes level anchor coordinates (<c>X, Y, Z</c> in metres and <c>YawDeg</c> around Y)
        /// for <paramref name="playerId"/> as seen by <paramref name="localPlayerId"/>.
        /// </summary>
        public static (float X, float Y, float Z, float YawDeg) LevelAnchor(
            PlayerLayout layout, IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId)
        {
            if (layout == PlayerLayout.Lanes)
            {
                int offset = Slot(IndexOf(sortedPlayerIds, playerId)) - Slot(IndexOf(sortedPlayerIds, localPlayerId));
                return (offset * LanesSpacingMetres, 0f, 0f, 0f);
            }

            if (layout == PlayerLayout.Front)
            {
                (float x, float z) = FrontPosition(sortedPlayerIds, localPlayerId, playerId);
                (float rx, float rz) = FrontPosition(sortedPlayerIds, playerId, localPlayerId);
                float viewDeg = (float)(Math.Atan2(x, z) * RadToDeg);
                float reverseViewDeg = (float)(Math.Atan2(rx, rz) * RadToDeg);
                return (x, 0f, z, 180f + viewDeg - reverseViewDeg);
            }

            // Gallery: circular ring centered behind the local player at (0, 0, -GalleryRadiusMetres).
            int ringSlots = Math.Max(GalleryMinSlots, sortedPlayerIds.Count);
            float ringStepDeg = 360f / ringSlots;
            int galleryOffset = Slot(IndexOf(sortedPlayerIds, playerId)) - Slot(IndexOf(sortedPlayerIds, localPlayerId));
            float yawDeg = galleryOffset * ringStepDeg;
            double rad = yawDeg * DegToRad;
            // Rotating (0, 0, +GalleryRadiusMetres) about Y by yawDeg then adding (0, 0, -GalleryRadiusMetres).
            float gx = (float)(Math.Sin(rad) * GalleryRadiusMetres);
            float gz = (float)(-GalleryRadiusMetres + Math.Cos(rad) * GalleryRadiusMetres);
            return (gx, 0f, gz, yawDeg);
        }

        /// <summary>
        /// Ring slot of the n-th player: 0, -1, +1, -2, +2 … so others stand on both sides.
        /// </summary>
        internal static int Slot(int index) => index % 2 == 0 ? index / 2 : -(index + 1) / 2;

        private static (float X, float Z) FrontPosition(IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId)
        {
            int count = sortedPlayerIds.Count;
            if (count <= 1)
            {
                return (FrontInnerXMetres, FrontBaseZMetres);
            }

            int localIdx = IndexOf(sortedPlayerIds, localPlayerId);
            int otherIdx = IndexOf(sortedPlayerIds, playerId);
            int rank = (otherIdx - localIdx + count) % count;
            if (rank == 0)
            {
                return (FrontInnerXMetres, FrontBaseZMetres);
            }

            int side;
            int sideSlot;
            if (count % 2 == 0 && rank == count / 2)
            {
                side = localPlayerId < playerId ? 1 : -1;
                sideSlot = rank - 1;
            }
            else if (rank * 2 < count)
            {
                side = 1;
                sideSlot = rank - 1;
            }
            else
            {
                side = -1;
                sideSlot = count - 1 - rank;
            }

            float x = side * (FrontInnerXMetres + sideSlot * FrontStepXMetres);
            float z = Math.Max(3.5f, FrontBaseZMetres - FrontCurveZMetres * sideSlot * sideSlot);
            return (x, z);
        }

        private static int IndexOf(IReadOnlyList<int> ids, int id)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id)
                {
                    return i;
                }
            }

            return 0;
        }
    }
}
