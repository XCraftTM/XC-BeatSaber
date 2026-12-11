#nullable enable
using System;
using System.Threading.Tasks;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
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
        private AsyncOperationHandle<AudioClip>? _gongHandle;
        private int _playGeneration;
        private bool _disposed;

        public LobbySounds(SiraLog log) => _log = log;

        public void PlayStartGong() => _ = PlayAsync(++_playGeneration);

        public void StopStartGong()
        {
            _playGeneration++;
            if (_source != null && _source.isPlaying)
            {
                _source.Stop();
                _log.Info("Start gong stopped.");
            }
        }

        public void Dispose()
        {
            _disposed = true;
            if (_source != null)
            {
                UnityEngine.Object.Destroy(_source.gameObject);
                _source = null;
            }

            if (_gongHandle.HasValue)
            {
                Addressables.Release(_gongHandle.Value);
                _gongHandle = null;
            }

            _gong = null;
        }

        private async Task PlayAsync(int generation)
        {
            try
            {
                if (_gong == null)
                {
                    AsyncOperationHandle<AudioClip> handle = Addressables.LoadAssetAsync<AudioClip>(GongKey);
                    AudioClip clip = await handle.Task;
                    if (_disposed)
                    {
                        Addressables.Release(handle);
                        return;
                    }

                    _gongHandle = handle;
                    _gong = clip;
                }

                if (_disposed || _gong == null || generation != _playGeneration)
                {
                    return;
                }

                if (_source == null)
                {
                    _source = new GameObject("XcLobbySounds").AddComponent<AudioSource>();
                    _source.spatialBlend = 0f;   // UI sound, not positional
                }

                _source.Stop();
                _source.clip = _gong;
                _source.Play();
                _log.Info("Start gong played.");
            }
            catch (Exception ex)
            {
                _log.Warn($"Start gong failed: {ex.Message}");
            }
        }
    }
}
