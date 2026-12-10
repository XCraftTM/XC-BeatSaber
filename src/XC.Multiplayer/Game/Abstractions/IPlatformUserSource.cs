#nullable enable
using System.Threading;
using System.Threading.Tasks;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Reads the local player's platform identity (Steam, Oculus, ...). Implemented per game version.</summary>
    internal interface IPlatformUserSource
    {
        /// <summary>Returns the local user identity, or null if unavailable.</summary>
        Task<PlatformUserIdentity?> GetUserAsync(CancellationToken cancellationToken);
    }
}
