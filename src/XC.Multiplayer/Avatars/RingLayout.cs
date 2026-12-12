#nullable enable
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using XC.Protocol.Models;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// Places the other players in both the lobby and levels so mutual gaze always lines up
    /// without mirroring: when A looks straight at B, B sees A's avatar turn straight at B.
    /// </summary>
    /// <remarks>
    /// Local frame: the local player stands at the origin and looks along +z.
    /// <list type="bullet">
    /// <item>Lobby (<see cref="LobbyAnchor"/>): front arc centered on the player behind the ~5 m
    /// menu screens (within ±52°, never behind the player), scaling radius gently from 6.5 m up to
    /// ~9.5 m at 10 players so neighbours always have &gt;= 2.15 m breathing room.</item>
    /// <item><see cref="PlayerLayout.Lanes"/>: straight side-by-side parallel lanes
    /// (<c>x = offset * LanesSpacingMetres</c>, <c>z = 0</c>, identity rotation) with zero circular curving.</item>
    /// <item><see cref="PlayerLayout.Front"/>: single gently-curved wing on each side, 50:50 left
    /// and right of the HUD counters with ~2.7 m spacing and no lanes or notes, facing inward with
    /// exact antisymmetric mutual-gaze alignment.</item>
    /// <item><see cref="PlayerLayout.Gallery"/>: everybody faces away from a small ring
    /// centre behind them, so the others stand behind on the left and right.</item>
    /// </list>
    /// </remarks>
    internal static class RingLayout
    {
        /// <summary>Lobby: minimum arc radius (metres) cleanly behind the ~5 m menu screens.</summary>
        public const float LobbyMinRadiusMetres = 6.5f;

        /// <summary>Lobby: minimum chord spacing between neighbours (metres) so players never crowd each other.</summary>
        public const float LobbyMinSpacingMetres = 2.15f;

        /// <summary>Lobby: maximum half-angle of the front arc (degrees); keeps everybody visible in front and facing inward.</summary>
        public const float LobbyArcMaxHalfDeg = 52f;

        /// <summary>Lanes: neighbours stand this far apart (metres), side-by-side.</summary>
        public const float LanesSpacingMetres = RingLayoutMath.LanesSpacingMetres;

        /// <summary>Front: lateral start offset (metres) cleanly outside the left/right HUD counters.</summary>
        public const float FrontInnerXMetres = RingLayoutMath.FrontInnerXMetres;

        /// <summary>Front: lateral spacing (metres) between adjacent players on each side wing.</summary>
        public const float FrontStepXMetres = RingLayoutMath.FrontStepXMetres;

        /// <summary>Front: forward depth (metres) of the innermost player beside each counter.</summary>
        public const float FrontBaseZMetres = RingLayoutMath.FrontBaseZMetres;

        /// <summary>Front: gentle quadratic curve pull-in (metres per slot²) so the wings curve softly instead of wrapping sharply.</summary>
        public const float FrontCurveZMetres = RingLayoutMath.FrontCurveZMetres;

        /// <summary>Gallery: ring radius (metres); neighbours stand ~1.5 m behind, ~2.6 m beside.</summary>
        public const float GalleryRadiusMetres = RingLayoutMath.GalleryRadiusMetres;

        /// <summary>Gallery: minimum number of slots on the small ring.</summary>
        public const int GalleryMinSlots = RingLayoutMath.GalleryMinSlots;

        /// <summary>Lobby anchor (position + rotation) of <paramref name="playerId"/> on the front arc behind the menus.</summary>
        public static (Vector3 Position, Quaternion Rotation) LobbyAnchor(IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId)
        {
            (float viewDeg, float radius) = LobbyPolar(sortedPlayerIds, localPlayerId, playerId);
            (float reverseViewDeg, _) = LobbyPolar(sortedPlayerIds, playerId, localPlayerId);
            return OnFrontArc(viewDeg, reverseViewDeg, radius);
        }

        /// <summary>Level anchor (position + rotation) of <paramref name="playerId"/> as seen by <paramref name="localPlayerId"/>.</summary>
        public static (Vector3 Position, Quaternion Rotation) Anchor(PlayerLayout layout, IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId)
        {
            (float x, float y, float z, float yawDeg) = RingLayoutMath.LevelAnchor(layout, sortedPlayerIds, localPlayerId, playerId);
            Quaternion rotation = yawDeg == 0f ? Quaternion.identity : Quaternion.Euler(0f, yawDeg, 0f);
            return (new Vector3(x, y, z), rotation);
        }

        /// <summary>
        /// Places a player on a player-centered front arc at viewing angle <paramref name="viewDeg"/>
        /// and <paramref name="radius"/>. Rotating the anchor by <c>180 + viewDeg - reverseViewDeg</c>
        /// guarantees exact mutual gaze without mirroring: when the remote player turns their head to
        /// <paramref name="reverseViewDeg"/> (looking at the local player), their world head yaw becomes
        /// <c>180 + viewDeg</c>, pointing straight back into the local player's eyes.
        /// </summary>
        private static (Vector3 Position, Quaternion Rotation) OnFrontArc(float viewDeg, float reverseViewDeg, float radius)
        {
            float rad = viewDeg * Mathf.Deg2Rad;
            var position = new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
            Quaternion rotation = Quaternion.Euler(0f, 180f + viewDeg - reverseViewDeg, 0f);
            return (position, rotation);
        }

        /// <summary>
        /// Antisymmetric (angle, radius) on the lobby front arc: if A sees B at +a, B sees A at -a.
        /// Keeps >= <see cref="LobbyMinSpacingMetres"/> between neighbours while staying within ±52°.
        /// </summary>
        private static (float ViewDeg, float Radius) LobbyPolar(IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId)
        {
            int count = sortedPlayerIds.Count;
            if (count <= 2)
            {
                return (0f, LobbyMinRadiusMetres);
            }

            int localIdx = IndexOf(sortedPlayerIds, localPlayerId);
            int otherIdx = IndexOf(sortedPlayerIds, playerId);
            int rank = (otherIdx - localIdx + count) % count;   // 1 .. count - 1
            if (rank == 0)
            {
                return (0f, LobbyMinRadiusMetres);
            }

            int others = count - 1;
            float step = others == 2 ? 44f : Mathf.Min(26f, (LobbyArcMaxHalfDeg * 2f) / (others - 1));
            float halfSpan = step * (others - 1) * 0.5f;
            float spacingRadius = LobbyMinSpacingMetres / (2f * Mathf.Sin(step * 0.5f * Mathf.Deg2Rad));
            float radius = Mathf.Max(LobbyMinRadiusMetres, spacingRadius);
            // Rank 1..others maps from +halfSpan (right) to -halfSpan (left); since rank(A->B) + rank(B->A) = count,
            // angle(A->B) = -angle(B->A) holds for every pair.
            return (halfSpan - (rank - 1) * step, radius);
        }

        /// <summary>Player ids in slot order.</summary>
        public static List<int> Sorted(IEnumerable<int> playerIds) => playerIds.OrderBy(id => id).ToList();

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
