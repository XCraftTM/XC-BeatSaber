#nullable enable
using System.Threading.Tasks;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Where custom levels live and how to make the game see new ones (SongCore).</summary>
    internal interface ISongLibrary
    {
        /// <summary>Absolute path of the custom levels folder.</summary>
        string CustomLevelsPath { get; }

        /// <summary>Rescans custom levels; completes when the game knows the new ones.</summary>
        Task RefreshAsync();
    }
}
