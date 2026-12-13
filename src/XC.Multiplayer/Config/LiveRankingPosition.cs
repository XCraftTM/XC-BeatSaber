#nullable enable
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace XC.Multiplayer.Config
{
    /// <summary>Where the floating live ranking panel sits during a round, relative to the player's platform.</summary>
    /// <remarks>Names and numbers match <c>LiveRankingPosition</c> in the Quest config, so one file works on both.</remarks>
    [JsonConverter(typeof(StringEnumConverter))]
    internal enum LiveRankingPosition
    {
        /// <summary>Far to the left of the lanes; the position before the setting existed.</summary>
        FarLeft = 0,

        /// <summary>Left of the lanes, just outside the game's left HUD column.</summary>
        Left = 1,

        /// <summary>Right of the lanes, just outside the game's right HUD column.</summary>
        Right = 2,

        /// <summary>Far to the right of the lanes.</summary>
        FarRight = 3,

        /// <summary>Above the lanes, tilted down towards the player.</summary>
        Top = 4,
    }
}
