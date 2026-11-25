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
    /// <item><see cref="PlayerLayout.Lanes"/>: everybody faces the ring centre in front
    /// (like the vanilla multiplayer), the others stand left and right, slightly ahead.</item>
    /// <item><see cref="PlayerLayout.Gallery"/>: everybody faces away from a small ring
    /// centre behind them, so the others stand behind on the left and right.</item>
    /// </list>
    /// At least <see cref="MinSlots"/> slots, so two or three players do not end up straight
    /// ahead of or behind each other.
    /// </remarks>
    internal static class RingLayout
    {
        /// <summary>Lanes: ring radius (metres). The lanes end well before the centre.</summary>
        public const float LanesRadiusMetres = 14f;

        /// <summary>Gallery: ring radius (metres); neighbours stand ~1.5 m behind, ~2.6 m beside.</summary>
        public const float GalleryRadiusMetres = 3f;

        /// <summary>Minimum number of slots on the ring.</summary>
        public const int MinSlots = 6;

        /// <summary>Anchor (position + rotation) of <paramref name="playerId"/> as seen by <paramref name="localPlayerId"/>.</summary>
        public static (Vector3 Position, Quaternion Rotation) Anchor(PlayerLayout layout, IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId)
        {
            int slots = Mathf.Max(MinSlots, sortedPlayerIds.Count);
            int offset = IndexOf(sortedPlayerIds, playerId) - IndexOf(sortedPlayerIds, localPlayerId);
            Quaternion turn = Quaternion.Euler(0f, offset * 360f / slots, 0f);

            // Rotating the local slot about the shared centre gives the other slot.
            Vector3 centre = layout == PlayerLayout.Gallery ? new Vector3(0f, 0f, -GalleryRadiusMetres) : new Vector3(0f, 0f, LanesRadiusMetres);
            Vector3 position = centre + turn * (Vector3.zero - centre);
            return (position, turn);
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
