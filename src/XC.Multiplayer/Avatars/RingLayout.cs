#nullable enable
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using XC.Protocol.Models;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// Places the other players during a level. Every client uses the same ring with one
    /// slot per player (sorted by player id) and only looks at it from its own slot, so the
    /// arrangement is one rigid layout for everybody: when A looks at B, B sees A looking at them.
    /// </summary>
    /// <remarks>
    /// Local frame: the local player stands at the origin and looks along +z.
    /// <list type="bullet">
    /// <item><see cref="PlayerLayout.Lanes"/>: everybody faces the centre of a big ring far ahead
    /// (like the vanilla multiplayer), the others stand left and right with almost parallel lanes.</item>
    /// <item><see cref="PlayerLayout.Gallery"/>: everybody faces away from a small ring
    /// centre behind them, so the others stand behind on the left and right.</item>
    /// </list>
    /// Lanes use a big ring (<see cref="LanesSlots"/> slots) so the lanes run almost parallel;
    /// Gallery a small one (at least <see cref="GalleryMinSlots"/> slots).
    /// </remarks>
    internal static class RingLayout
    {
        /// <summary>Lanes: slots on the big ring; 15° apart, so neighbouring lanes run almost parallel.</summary>
        public const int LanesSlots = 24;

        /// <summary>Lanes: neighbours stand this far apart (metres), like the vanilla lanes.</summary>
        public const float LanesSpacingMetres = 4.5f;

        /// <summary>Gallery: ring radius (metres); neighbours stand ~1.5 m behind, ~2.6 m beside.</summary>
        public const float GalleryRadiusMetres = 3f;

        /// <summary>Gallery: minimum number of slots on the small ring.</summary>
        public const int GalleryMinSlots = 6;

        /// <summary>Anchor (position + rotation) of <paramref name="playerId"/> as seen by <paramref name="localPlayerId"/>.</summary>
        public static (Vector3 Position, Quaternion Rotation) Anchor(PlayerLayout layout, IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId)
        {
            bool gallery = layout == PlayerLayout.Gallery;
            int slots = gallery ? Mathf.Max(GalleryMinSlots, sortedPlayerIds.Count) : Mathf.Max(LanesSlots, sortedPlayerIds.Count);
            float stepDeg = 360f / slots;
            int offset = Slot(IndexOf(sortedPlayerIds, playerId)) - Slot(IndexOf(sortedPlayerIds, localPlayerId));
            Quaternion turn = Quaternion.Euler(0f, offset * stepDeg, 0f);

            // Rotating the local slot about the shared centre gives the other slot.
            float lanesRadius = LanesSpacingMetres / (2f * Mathf.Sin(stepDeg * 0.5f * Mathf.Deg2Rad));
            Vector3 centre = gallery ? new Vector3(0f, 0f, -GalleryRadiusMetres) : new Vector3(0f, 0f, lanesRadius);
            Vector3 position = centre + turn * (Vector3.zero - centre);
            return (position, turn);
        }

        /// <summary>
        /// Ring slot of the n-th player: 0, -1, +1, -2, +2 … so the others stand on both
        /// sides (still one shared, rigid arrangement for everybody).
        /// </summary>
        private static int Slot(int index) => index % 2 == 0 ? index / 2 : -(index + 1) / 2;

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
