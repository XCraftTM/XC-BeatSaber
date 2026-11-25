#nullable enable
using System.Threading.Tasks;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Plays a level's song in the menu, e.g. while others play a round (#4).</summary>
    internal interface ILobbyMusic
    {
        /// <summary>Plays <paramref name="level"/> from <paramref name="positionSec"/>; false if unavailable.</summary>
        Task<bool> PlayAsync(LevelRef level, float positionSec, float volume);

        /// <summary>Returns to the normal menu music.</summary>
        void Stop();
    }
}
