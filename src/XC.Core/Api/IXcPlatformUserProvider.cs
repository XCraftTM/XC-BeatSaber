#nullable enable
using System.Threading;
using System.Threading.Tasks;
using XC.Protocol.Models;

namespace XC.Core.Api
{
    /// <summary>Platform-independent snapshot of the local Beat Saber player's identity.</summary>
    public sealed class XcPlatformUser
    {
        /// <summary>Creates a new platform user snapshot.</summary>
        public XcPlatformUser(string userId, string displayName, Platform platform)
        {
            UserId = userId;
            DisplayName = displayName;
            Platform = platform;
        }

        /// <summary>Platform user id (e.g. Steam64 or Meta user id), or empty if unavailable.</summary>
        public string UserId { get; }

        /// <summary>Player's platform display name, or empty if unavailable.</summary>
        public string DisplayName { get; }

        /// <summary>Storefront platform reported by the game.</summary>
        public Platform Platform { get; }
    }

    /// <summary>
    /// Reads the local player's platform identity (Steam / Oculus) without exposing
    /// game-version-specific Beat Saber platform types to modules.
    /// </summary>
    public interface IXcPlatformUserProvider
    {
        /// <summary>Returns the current user's identity, or <c>null</c> when unavailable (e.g. offline/mocked).</summary>
        Task<XcPlatformUser?> GetUserAsync(CancellationToken cancellationToken = default);
    }
}
