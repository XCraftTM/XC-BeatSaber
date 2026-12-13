#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BeatSaber.AvatarCore;
using BeatSaber.BeatAvatarSDK;
using SiraUtil.Logging;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;
using Avatar = BeatSaber.AvatarCore.Avatar;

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
    internal sealed class VanillaAvatars : IVanillaAvatars, IDisposable
    {
        private readonly SiraLog _log;
        private readonly SemaphoreSlim _randomGate = new SemaphoreSlim(1, 1);
        private AvatarSystemCollection? _collection;
        private PlayerDataModel? _playerData;
        private AvatarDataModel? _avatarData;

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
            _avatarData = avatarData;
            if (_avatarData != null)
            {
                _avatarData.didChangeAvatarDataEvent += OnAvatarDataChanged;
            }

            _log.Info("Game avatar system available.");
        }

        public void Dispose()
        {
            if (_avatarData != null)
            {
                _avatarData.didChangeAvatarDataEvent -= OnAvatarDataChanged;
                _avatarData = null;
            }

            _randomGate.Dispose();
        }

        private void OnAvatarDataChanged(AvatarData _) => LocalLookChanged?.Invoke();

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
            IAvatarSystem? system = _collection.GetAvatarSystem(_playerData.playerData.selectedAvatarSystemTypeId);
            if (system == null)
            {
                return null;
            }

            // The game's randomizer uses global UnityEngine.Random: serialize calls so concurrent
            // joins do not overwrite each other's seed across the await.
            await _randomGate.WaitAsync();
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
                _randomGate.Release();
            }

            var look = new AvatarLook();
            if (entry.data != null && entry.data.Length <= AvatarLook.MaxEntryBytes)
            {
                look.Entries.Add((entry.avatarTypeIdentifierHash, entry.data));
            }

            return look.Entries.Count > 0 ? look : null;
        }

        public bool CanShow(AvatarLook look) => FindSystem(look) != null;

        public async Task<IAvatarView?> CreateAsync(AvatarLook look, Transform parent)
        {
            if (_collection == null || parent == null)
            {
                return null;
            }

            AvatarSystemCollection collection = _collection;
            IAvatarSystem? system = FindSystem(look);
            if (system == null)
            {
                return null;
            }

            // container null: the avatar adapter injects from its own container (AvatarPartsModel).
            Avatar? avatar = await system.InstantiateAvatar(AvatarDisplayContext.MultiplayerGameplay, 0, null);
            if (avatar == null)
            {
                return null;
            }

            if (parent == null)
            {
                UnityEngine.Object.Destroy(avatar.gameObject);
                return null;   // the player left while the avatar was loading
            }

            avatar.transform.SetParent(parent, false);
            avatar.transform.localPosition = Vector3.zero;
            avatar.transform.localRotation = Quaternion.identity;
            var view = new View(avatar, avatar.GetComponentInChildren<BeatAvatarPoseController>(), collection, system);
            view.SetLook(look);
            return view;
        }

        /// <summary>
        /// The first avatar system installed on this client for one of the look's entries. Every entry is
        /// checked so crossplay payloads with several avatar systems (e.g. Quest Meta + BeatAvatar) resolve.
        /// </summary>
        private IAvatarSystem? FindSystem(AvatarLook look)
        {
            if (_collection == null)
            {
                return null;
            }

            foreach ((uint TypeHash, byte[] Data) entry in look.Entries)
            {
                IAvatarSystem? system = _collection.GetAvatarSystem(entry.TypeHash);
                if (system != null)
                {
                    return system;
                }
            }

            return null;
        }

        private sealed class View : IAvatarView
        {
            private readonly Avatar _avatar;
            private readonly BeatAvatarPoseController? _pose;
            private readonly AvatarSystemCollection _collection;
            private readonly IAvatarSystem _system;

            public View(Avatar avatar, BeatAvatarPoseController? pose, AvatarSystemCollection collection, IAvatarSystem system)
            {
                _avatar = avatar;
                _pose = pose;
                _collection = collection;
                _system = system;
            }

            public void SetLook(AvatarLook look)
            {
                if (_avatar == null)
                {
                    return;
                }

                // Only the entries of this avatar's own system: the game hands the provider's data to it unfiltered.
                List<MultiplayerAvatarData> entries = look.Entries
                    .Where(e => ReferenceEquals(_collection.GetAvatarSystem(e.TypeHash), _system))
                    .Select(e => new MultiplayerAvatarData(e.TypeHash, e.Data))
                    .ToList();
                if (entries.Count == 0)
                {
                    return;
                }

                var data = new MultiplayerAvatarsData(entries, entries.Select(e => e.avatarTypeIdentifierHash));
                _avatar.SetVisualDataProvider(new StaticAvatarVisualDataProvider(data));
            }

            public void SetPose(Vector3 headPosition, Quaternion headRotation, Vector3 leftPosition, Quaternion leftRotation, Vector3 rightPosition, Quaternion rightRotation)
            {
                if (_pose != null)
                {
                    _pose.UpdateTransforms(headPosition, leftPosition, rightPosition, headRotation, leftRotation, rightRotation);
                }
            }

            public void SetVisible(bool visible)
            {
                if (_avatar != null && _avatar.gameObject.activeSelf != visible)
                {
                    _avatar.gameObject.SetActive(visible);
                }
            }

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
