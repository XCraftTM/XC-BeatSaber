#nullable enable
namespace XC.Multiplayer.UI
{
    /// <summary>What the right lobby screen shows.</summary>
    internal enum RightPanel
    {
        /// <summary>The vanilla player list.</summary>
        Players,

        /// <summary>The leaderboard of the selected level.</summary>
        Leaderboard,

        /// <summary>The room settings (host can edit).</summary>
        Settings,

        /// <summary>XC Multiplayer client settings.</summary>
        ModSettings,
    }
}
