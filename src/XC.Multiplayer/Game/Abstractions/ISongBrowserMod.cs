#nullable enable
namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>An installed song search/download mod that can be opened from the lobby.</summary>
    internal interface ISongBrowserMod
    {
        /// <summary>True if the mod is installed and could be found.</summary>
        bool IsAvailable { get; }

        /// <summary>Opens the mod on top of the current menu; closing it returns there.</summary>
        void Open();
    }
}
