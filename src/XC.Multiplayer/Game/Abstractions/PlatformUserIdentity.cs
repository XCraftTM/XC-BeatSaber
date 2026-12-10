#nullable enable
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Platform-neutral local user identity read from the game's platform SDK.</summary>
    internal sealed class PlatformUserIdentity
    {
        public PlatformUserIdentity(string userId, string userName, Platform platform)
        {
            UserId = userId;
            UserName = userName;
            Platform = platform;
        }

        public string UserId { get; }

        public string UserName { get; }

        public Platform Platform { get; }
    }
}
