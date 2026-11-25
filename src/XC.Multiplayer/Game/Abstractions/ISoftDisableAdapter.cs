#nullable enable
namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>
    /// Can switch a known gameplay mod off for XC rounds without uninstalling it (#5).
    /// </summary>
    internal interface ISoftDisableAdapter
    {
        /// <summary>BSIPA plugin id of the mod, e.g. "IntroSkip".</summary>
        string ModId { get; }

        /// <summary>True if the mod is installed and the adapter is active.</summary>
        bool IsAvailable { get; }

        /// <summary>While true the mod does nothing in levels.</summary>
        bool Neutralized { get; set; }
    }
}
