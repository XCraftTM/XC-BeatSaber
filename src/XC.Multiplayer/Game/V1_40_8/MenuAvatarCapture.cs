#nullable enable
using BeatSaber.AvatarCore;
using BeatSaber.BeatAvatarSDK;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Hands the menu's avatar system to <see cref="VanillaAvatars"/> (menu context).</summary>
    internal sealed class MenuAvatarCapture : IInitializable
    {
        private readonly VanillaAvatars _avatars;
        private readonly AvatarSystemCollection? _collection;
        private readonly PlayerDataModel _playerData;
        private readonly AvatarDataModel? _avatarData;

        public MenuAvatarCapture(VanillaAvatars avatars, PlayerDataModel playerData,
            [InjectOptional] AvatarSystemCollection? collection, [InjectOptional] AvatarDataModel? avatarData)
        {
            _avatars = avatars;
            _playerData = playerData;
            _collection = collection;
            _avatarData = avatarData;
        }

        public void Initialize()
        {
            if (_collection != null)
            {
                _avatars.Capture(_collection, _playerData, _avatarData);
            }
        }
    }
}
