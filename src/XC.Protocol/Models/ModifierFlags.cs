#nullable enable
using System;

namespace XC.Protocol.Models
{
    /// <summary>On/off gameplay modifiers forced by the room for a round.</summary>
    /// <remarks>
    /// Serialized as uint. Our own flag set; the game adapter maps it to the game's
    /// modifier type. Never reuse a bit.
    /// </remarks>
    [Flags]
    public enum ModifierFlags : uint
    {
        /// <summary>No modifiers.</summary>
        None = 0,

        /// <summary>No Fail.</summary>
        NoFail = 1 << 0,

        /// <summary>One Life (instant fail).</summary>
        InstaFail = 1 << 1,

        /// <summary>Four Lives (battery energy).</summary>
        BatteryEnergy = 1 << 2,

        /// <summary>No Bombs.</summary>
        NoBombs = 1 << 3,

        /// <summary>No Walls (obstacles).</summary>
        NoWalls = 1 << 4,

        /// <summary>No Arrows.</summary>
        NoArrows = 1 << 5,

        /// <summary>Ghost Notes.</summary>
        GhostNotes = 1 << 6,

        /// <summary>Disappearing Arrows.</summary>
        DisappearingArrows = 1 << 7,

        /// <summary>Small Notes.</summary>
        SmallNotes = 1 << 8,

        /// <summary>Pro Mode.</summary>
        ProMode = 1 << 9,

        /// <summary>Strict Angles.</summary>
        StrictAngles = 1 << 10,

        /// <summary>Zen Mode.</summary>
        ZenMode = 1 << 11
    }
}
