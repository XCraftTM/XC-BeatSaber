#nullable enable
using System.Collections.Generic;
using System.Threading.Tasks;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Levels installed and owned on this PC (menu context).</summary>
    internal interface ILevelCatalog
    {
        /// <summary>All playable, owned levels (OST, extras, owned DLC, custom), sorted by song name.</summary>
        Task<IReadOnlyList<InstalledLevel>> GetLevelsAsync();

        /// <summary>True if <paramref name="level"/> is installed, owned and has the difficulty.</summary>
        Task<bool> IsAvailableAsync(LevelRef level);
    }
}
