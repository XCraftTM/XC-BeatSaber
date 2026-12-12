#nullable enable
using System.Threading;
using System.Threading.Tasks;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Adapts <see cref="IXcPlatformUserProvider"/> to <see cref="IPlatformUserSource"/>.</summary>
    /// <remarks>Verified: 1.40.8 &amp; 1.44.1 (platform-specific Beat Saber API lives in XC.Core).</remarks>
    internal sealed class PlatformUserSource : IPlatformUserSource
    {
        private readonly IXcPlatformUserProvider? _platformUser;

        public PlatformUserSource([InjectOptional] IXcPlatformUserProvider? platformUser) => _platformUser = platformUser;

        public async Task<PlatformUserIdentity?> GetUserAsync(CancellationToken cancellationToken)
        {
            if (_platformUser == null)
            {
                return null;
            }

            XcPlatformUser? info = await _platformUser.GetUserAsync(cancellationToken).ConfigureAwait(false);
            return info == null
                ? null
                : new PlatformUserIdentity(info.UserId, info.DisplayName, info.Platform);
        }
    }
}
