#nullable enable
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using XC.Core.Api;
using XC.Protocol.Models;
using Zenject;
#if BS_1_44_1
using OculusStudios.Platform.Core;
#endif

namespace XC.Core.Game
{
    /// <summary>
    /// Adapts Beat Saber's platform user service to <see cref="IXcPlatformUserProvider"/>:
    /// <c>OculusStudios.Platform.Core.IPlatform</c> on 1.44.1+, and
    /// <c>IPlatformUserModel</c> on 1.40.8.
    /// </summary>
    internal sealed class GamePlatformUserProvider : IXcPlatformUserProvider
    {
#if BS_1_44_1
        private readonly IPlatform? _platform;

        public GamePlatformUserProvider([InjectOptional] IPlatform? platform) => _platform = platform;

        public Task<XcPlatformUser?> GetUserAsync(CancellationToken cancellationToken = default)
        {
            IPlatformUser? user = _platform?.user;
            if (user == null)
            {
                return Task.FromResult<XcPlatformUser?>(null);
            }

            Platform platform = _platform!.vendor switch
            {
                Vendor.Valve => Platform.Steam,
                Vendor.Meta => Platform.Oculus,
                _ => Platform.Unknown,
            };
            string userId = user.userId != 0
                ? user.userId.ToString(CultureInfo.InvariantCulture)
                : string.Empty;
            return Task.FromResult<XcPlatformUser?>(new XcPlatformUser(userId, user.displayName ?? string.Empty, platform));
        }
#else
        private readonly IPlatformUserModel? _platformUser;

        public GamePlatformUserProvider([InjectOptional] IPlatformUserModel? platformUser) => _platformUser = platformUser;

        public async Task<XcPlatformUser?> GetUserAsync(CancellationToken cancellationToken = default)
        {
            if (_platformUser == null)
            {
                return null;
            }

            UserInfo? info = await _platformUser.GetUserInfo(cancellationToken).ConfigureAwait(false);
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
            return new XcPlatformUser(info.platformUserId ?? string.Empty, info.userName ?? string.Empty, platform);
        }
#endif
    }
}
