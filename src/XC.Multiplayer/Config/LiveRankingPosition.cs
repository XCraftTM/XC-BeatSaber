#nullable enable
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace XC.Multiplayer.Config
{
    /// <summary>Predefined anchor positions for the built-in floating live scoreboard during a round.</summary>
    /// <remarks>Names and integer values match <c>LiveRankingPosition</c> in the Quest config, so one config works on both.</remarks>
    [JsonConverter(typeof(StringEnumConverter))]
    internal enum LiveRankingPosition
    {
        /// <summary>Far to the left of the lanes (legacy default).</summary>
        FarLeft = 0,

        /// <summary>Left of the lanes, just outside the game's left HUD column.</summary>
        Left = 1,

        /// <summary>Right of the lanes, just outside the game's right HUD column.</summary>
        Right = 2,

        /// <summary>Far to the right of the lanes.</summary>
        FarRight = 3,

        /// <summary>Centered above the highway, tilted down toward the player.</summary>
        Top = 4,

        /// <summary>Upper-left above the left HUD column, tilted toward the player.</summary>
        TopLeft = 5,

        /// <summary>Upper-right above the right HUD column, tilted toward the player.</summary>
        TopRight = 6,

        /// <summary>Lower-left beside the track, angled slightly upward.</summary>
        BottomLeft = 7,

        /// <summary>Lower-right beside the track, angled slightly upward.</summary>
        BottomRight = 8,

        /// <summary>Directly below the vanilla Combo counter on the left.</summary>
        BelowCombo = 9,

        /// <summary>Directly below the vanilla Multiplier ring on the right.</summary>
        BelowMultiplier = 10,

        /// <summary>Centered on the track floor in front of the player, tilted up so it reads cleanly while looking ahead.</summary>
        Floor = 11,

        /// <summary>On the floor to the left of the track, angled up toward the player.</summary>
        FloorLeft = 12,

        /// <summary>On the floor to the right of the track, angled up toward the player.</summary>
        FloorRight = 13,

        /// <summary>Hide the live scoreboard during gameplay.</summary>
        Off = 14,
    }
}
