#nullable enable
namespace XC.Protocol.Models
{
    /// <summary>How the other players are placed around a player during a level.</summary>
    /// <remarks>
    /// Serialized as one byte. Never renumber existing values. Both layouts are one shared
    /// arrangement for everybody (a ring), so two players looking at each other also see
    /// each other looking back.
    /// </remarks>
    public enum PlayerLayout : byte
    {
        /// <summary>Like the vanilla multiplayer: everybody on a ring with an own lane that flashes red on misses.</summary>
        Lanes = 0,

        /// <summary>Spectator rows: the others stand behind on the left and right, without lanes.</summary>
        Gallery = 1,

        /// <summary>
        /// Front circle without lanes or notes: the other players stand 50:50 front-left and front-right
        /// on a shared rigid circle with wide spacing, facing inward toward the centre so mutual gaze
        /// aligns without mirroring.
        /// </summary>
        Front = 2,
    }
}
