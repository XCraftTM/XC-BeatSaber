#nullable enable
using System;
using System.Threading.Tasks;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.AddressableAssets;
using XC.Multiplayer.Game.Abstractions;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Plays the vanilla multiplayer lobby gong in the menu.</summary>
    /// <remarks>
    /// Asset (Addressables, verified 1.40.8): "Assets/Audio/SFX/Multiplayer/MultiplayerLobbyGong.wav".
    /// Missing asset → logged, no sound.
    /// </remarks>
    internal sealed class LobbySounds : ILobbySounds, IDisposable
    {
        private const string GongKey = "Assets/Audio/SFX/Multiplayer/MultiplayerLobbyGong.wav";

        private readonly SiraLog _log;
        private AudioSource? _source;
        private AudioClip? _gong;

        public LobbySounds(SiraLog log) => _log = log;

        public void PlayStartGong() => _ = PlayAsync();

        public void Dispose()
        {
            if (_source != null)
            {
                UnityEngine.Object.Destroy(_source.gameObject);
            }
        }

        private async Task PlayAsync()
        {
            try
            {
                _gong ??= await Addressables.LoadAssetAsync<AudioClip>(GongKey).Task;
                if (_source == null)
                {
                    _source = new GameObject("XcLobbySounds").AddComponent<AudioSource>();
                    _source.spatialBlend = 0f;   // UI sound, not positional
                }

                _source.PlayOneShot(_gong);
                _log.Info("Start gong played.");
            }
            catch (Exception ex)
            {
                _log.Warn($"Start gong failed: {ex.Message}");
            }
        }
    }
}
