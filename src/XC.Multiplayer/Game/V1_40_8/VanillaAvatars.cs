#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BeatSaber.AvatarCore;
using BeatSaber.BeatAvatarSDK;
using SiraUtil.Logging;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Creates the game's own avatars (BeatAvatar) and reads the local avatar look.
    /// </summary>
    /// <remarks>
    /// Verified: 1.40.8 (BeatSaber.AvatarCore: AvatarSystemCollection.GetMultiplayerAvatarsData,
    /// GetAvatarSystem(uint), IAvatarSystem.InstantiateAvatar, Avatar.SetVisualDataProvider,
    /// StaticAvatarVisualDataProvider; BeatSaber.BeatAvatarSDK: BeatAvatarPoseController.UpdateTransforms,
    /// AvatarDataModel.didChangeAvatarDataEvent). The collection lives in the menu container and
    /// is captured by <see cref="MenuAvatarCapture"/>, so levels can use it too.
    /// </remarks>
    internal sealed class VanillaAvatars : IVanillaAvatars
    {
        private readonly SiraLog _log;
        private AvatarSystemCollection? _collection;
        private PlayerDataModel? _playerData;

        public VanillaAvatars(SiraLog log) => _log = log;

        public event Action? LocalLookChanged;

        public bool IsAvailable => _collection != null;

        /// <summary>Called from the menu, where the game binds these types.</summary>
        internal void Capture(AvatarSystemCollection collection, PlayerDataModel playerData, AvatarDataModel? avatarData)
        {
            if (_collection != null)
            {
                return;
            }

            _collection = collection;
            _playerData = playerData;
            if (avatarData != null)
            {
                avatarData.didChangeAvatarDataEvent += _ => LocalLookChanged?.Invoke();
            }

            _log.Info("Game avatar system available.");
        }

        public async Task<AvatarLook?> GetLocalLookAsync()
        {
            if (_collection == null || _playerData == null)
            {
                return null;
            }

            // The avatar data file loads asynchronously at startup.
            await _collection.anyAvatarCreated;
            MultiplayerAvatarsData data = await _collection.GetMultiplayerAvatarsData(_playerData.playerData.selectedAvatarSystemTypeId);
            var look = new AvatarLook();
            foreach (MultiplayerAvatarData entry in data.multiplayerAvatarsData.Take(AvatarLook.MaxEntries))
            {
                if (entry.data != null && entry.data.Length <= AvatarLook.MaxEntryBytes)
                {
                    look.Entries.Add((entry.avatarTypeIdentifierHash, entry.data));
                }
            }

            return look;
        }

        public async Task<AvatarLook?> CreateRandomLookAsync(int seed)
        {
            if (_collection == null || _playerData == null)
            {
                return null;
            }

            await _collection.anyAvatarCreated;
            IAvatarSystem system = _collection.GetAvatarSystem(_playerData.playerData.selectedAvatarSystemTypeId);

            // The game's randomizer uses UnityEngine.Random: seed it for a stable look, then restore.
            UnityEngine.Random.State saved = UnityEngine.Random.state;
            MultiplayerAvatarData entry;
            try
            {
                UnityEngine.Random.InitState(seed);
                entry = await system.__GetRandomizedMultiplayerAvatarsData();
            }
            finally
            {
                UnityEngine.Random.state = saved;
            }

            var look = new AvatarLook();
            if (entry.data != null && entry.data.Length <= AvatarLook.MaxEntryBytes)
            {
                look.Entries.Add((entry.avatarTypeIdentifierHash, entry.data));
            }

            return look.Entries.Count > 0 ? look : null;
        }

        public async Task<IAvatarView?> CreateAsync(AvatarLook look, Transform parent)
        {
            if (_collection == null || look.Entries.Count == 0)
            {
                return null;
            }

            var entries = look.Entries.Select(e => new MultiplayerAvatarData(e.TypeHash, e.Data)).ToList();
            var data = new MultiplayerAvatarsData(entries, entries.Select(e => e.avatarTypeIdentifierHash));
            IAvatarSystem system = _collection.GetAvatarSystem(entries[0].avatarTypeIdentifierHash);

            // container null: the avatar adapter injects from its own container (AvatarPartsModel).
            Avatar avatar = await system.InstantiateAvatar(AvatarDisplayContext.MultiplayerGameplay, 0, null);
            if (parent == null)
            {
                UnityEngine.Object.Destroy(avatar.gameObject);
                return null;   // the player left while the avatar was loading
            }

            avatar.transform.SetParent(parent, false);
            avatar.transform.localPosition = Vector3.zero;
            avatar.transform.localRotation = Quaternion.identity;
            avatar.SetVisualDataProvider(new StaticAvatarVisualDataProvider(data));
            return new View(avatar, avatar.GetComponentInChildren<BeatAvatarPoseController>());
        }

        private sealed class View : IAvatarView
        {
            private readonly Avatar _avatar;
            private readonly BeatAvatarPoseController? _pose;

            public View(Avatar avatar, BeatAvatarPoseController? pose)
            {
                _avatar = avatar;
                _pose = pose;
            }

            public void SetPose(Vector3 headPosition, Quaternion headRotation, Vector3 leftPosition, Quaternion leftRotation, Vector3 rightPosition, Quaternion rightRotation) =>
                _pose?.UpdateTransforms(headPosition, leftPosition, rightPosition, headRotation, leftRotation, rightRotation);

            public void Destroy()
            {
                if (_avatar != null)
                {
                    UnityEngine.Object.Destroy(_avatar.gameObject);
                }
            }
        }
    }
}
