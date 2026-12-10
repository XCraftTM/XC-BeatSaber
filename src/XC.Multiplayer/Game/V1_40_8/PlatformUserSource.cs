#nullable enable
using System.Threading;
using System.Threading.Tasks;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Adapts Beat Saber's <see cref="IPlatformUserModel"/> to <see cref="IPlatformUserSource"/>.</summary>
    /// <remarks>Verified: 1.40.8 (PlatformUserModel.dll).</remarks>
    internal sealed class PlatformUserSource : IPlatformUserSource
    {
        private readonly IPlatformUserModel? _platformUser;

        public PlatformUserSource([InjectOptional] IPlatformUserModel? platformUser) => _platformUser = platformUser;

        public async Task<PlatformUserIdentity?> GetUserAsync(CancellationToken cancellationToken)
        {
            if (_platformUser == null)
            {
                return null;
            }

            UserInfo? info = await _platformUser.GetUserInfo(cancellationToken);
            if (info == null)
            {
                return null;
            }

            Platform platform = info.platform switch
            {
                UserInfo.Platform.Steam => Platform.Steam,
                UserInfo.Platform.Oculus => Platform.Oculus,
                _ => Platform.Unknown,
            };
            return new PlatformUserIdentity(info.platformUserId ?? string.Empty, info.userName ?? string.Empty, platform);
        }
    }
}
