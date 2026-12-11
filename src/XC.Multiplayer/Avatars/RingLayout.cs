#nullable enable
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using XC.Protocol.Models;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// Places the other players in both the lobby and levels. Every client uses the same
    /// rigid circle with one slot per player (sorted by player id) and only views it from
    /// its own slot, so mutual gaze always lines up without mirroring: when A looks at B,
    /// B sees A looking straight at B.
    /// </summary>
    /// <remarks>
    /// Local frame: the local player stands at the origin and looks along +z.
    /// <list type="bullet">
    /// <item>Lobby (<see cref="LobbyAnchor"/>): everybody faces the centre of a circle in
    /// front of the player (behind the menu screens, never behind the player). 2 players =
    /// directly opposite, 3 = front-left and front-right, 4 = front-left, front-right and
    /// opposite, etc.</item>
    /// <item><see cref="PlayerLayout.Lanes"/>: everybody faces the centre of a big ring far ahead
    /// (like the vanilla multiplayer), the others stand left and right with almost parallel lanes.</item>
    /// <item><see cref="PlayerLayout.Front"/>: odd-slot circle in front of the player with wide
    /// spacing and no lanes/notes, splitting players 50:50 front-left and front-right while keeping
    /// the centre note highway completely clear.</item>
    /// <item><see cref="PlayerLayout.Gallery"/>: everybody faces away from a small ring
    /// centre behind them, so the others stand behind on the left and right.</item>
    /// </list>
    /// </remarks>
    internal static class RingLayout
    {
        /// <summary>Lobby: minimum circle radius (metres); keeps 2-, 3- and 4-player lobbies cleanly behind the ~5 m menu screens.</summary>
        public const float LobbyMinRadiusMetres = 4.25f;

        /// <summary>Lobby: minimum chord spacing between neighbours (metres), keeping every avatar >= 6 m from the player (behind the ~5 m menu screens).</summary>
        public const float LobbyMinSpacingMetres = 6.0f;

        /// <summary>Lanes: slots on the big ring; 15° apart, so neighbouring lanes run almost parallel.</summary>
        public const int LanesSlots = 24;

        /// <summary>Lanes: neighbours stand this far apart (metres), like the vanilla lanes.</summary>
        public const float LanesSpacingMetres = 4.5f;

        /// <summary>Front: minimum circle radius (metres) for small lobbies.</summary>
        public const float FrontMinRadiusMetres = 6.0f;

        /// <summary>Front: minimum chord spacing between neighbours (metres); also guarantees >= 3 m lateral clearance from the centre highway.</summary>
        public const float FrontSpacingMetres = 6.0f;

        /// <summary>Gallery: ring radius (metres); neighbours stand ~1.5 m behind, ~2.6 m beside.</summary>
        public const float GalleryRadiusMetres = 3f;

        /// <summary>Gallery: minimum number of slots on the small ring.</summary>
        public const int GalleryMinSlots = 6;

        /// <summary>Lobby anchor (position + rotation) of <paramref name="playerId"/> on the shared front circle behind the menus.</summary>
        public static (Vector3 Position, Quaternion Rotation) LobbyAnchor(IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId)
        {
            int slots = Mathf.Max(2, sortedPlayerIds.Count);
            float stepDeg = 360f / slots;
            float spacingRadius = LobbyMinSpacingMetres / (2f * Mathf.Sin(stepDeg * 0.5f * Mathf.Deg2Rad));
            float radius = Mathf.Max(LobbyMinRadiusMetres, spacingRadius);
            return OnCircle(sortedPlayerIds, localPlayerId, playerId, stepDeg, new Vector3(0f, 0f, radius));
        }

        /// <summary>Level anchor (position + rotation) of <paramref name="playerId"/> as seen by <paramref name="localPlayerId"/>.</summary>
        public static (Vector3 Position, Quaternion Rotation) Anchor(PlayerLayout layout, IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId)
        {
            if (layout == PlayerLayout.Front)
            {
                // Always an odd slot count >= 3 so no two slots are ever 180° apart (keeps the centre note highway clear).
                int count = Mathf.Max(2, sortedPlayerIds.Count);
                int slots = count % 2 == 1 ? Mathf.Max(3, count) : count + 1;
                float stepDeg = 360f / slots;
                float spacingRadius = FrontSpacingMetres / (2f * Mathf.Sin(stepDeg * 0.5f * Mathf.Deg2Rad));
                float radius = Mathf.Max(FrontMinRadiusMetres, spacingRadius);
                return OnCircle(sortedPlayerIds, localPlayerId, playerId, stepDeg, new Vector3(0f, 0f, radius));
            }

            bool gallery = layout == PlayerLayout.Gallery;
            int ringSlots = gallery ? Mathf.Max(GalleryMinSlots, sortedPlayerIds.Count) : Mathf.Max(LanesSlots, sortedPlayerIds.Count);
            float ringStepDeg = 360f / ringSlots;
            float lanesRadius = LanesSpacingMetres / (2f * Mathf.Sin(ringStepDeg * 0.5f * Mathf.Deg2Rad));
            Vector3 centre = gallery ? new Vector3(0f, 0f, -GalleryRadiusMetres) : new Vector3(0f, 0f, lanesRadius);
            return OnCircle(sortedPlayerIds, localPlayerId, playerId, ringStepDeg, centre);
        }

        private static (Vector3 Position, Quaternion Rotation) OnCircle(IReadOnlyList<int> sortedPlayerIds, int localPlayerId, int playerId, float stepDeg, Vector3 centre)
        {
            int offset = Slot(IndexOf(sortedPlayerIds, playerId)) - Slot(IndexOf(sortedPlayerIds, localPlayerId));
            Quaternion turn = Quaternion.Euler(0f, offset * stepDeg, 0f);

            // Rotating the local slot about the shared centre gives the other slot in one rigid frame.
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
