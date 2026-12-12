#nullable enable
using System;
using SiraUtil.Logging;
using XC.Multiplayer.Game.Abstractions;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Holds GameSongController.StartSong until <see cref="ReleaseAtRoundTime"/> (see
    /// <see cref="Patches.SongStartPatch"/>). While held the level is fully loaded but
    /// the audio time does not advance, so no notes move.
    /// </summary>
    /// <remarks>Verified: 1.40.8 (docs/game-hooks.md H5).</remarks>
    internal sealed class SongStartGate : ISongStartGate, IDisposable
    {
        private readonly SiraLog _log;
        private readonly IReturnToMenuController? _returnToMenu;
        private readonly GameScenesManager? _gameScenesManager;
        private bool _armed;
        private bool _releasing;
        private bool _returningToMenu;
        private GameSongController? _controller;
        private float _heldOffsetSec;
        private PauseController? _pause;
        private float _levelStartSongTime;
        private float _timeScale = 1f;
        private AudioTimeSyncController? _audio;

        public SongStartGate(SiraLog log, [InjectOptional] IReturnToMenuController? returnToMenu = null,
            [InjectOptional] GameScenesManager? gameScenesManager = null)
        {
            _log = log;
            _returnToMenu = returnToMenu;
            _gameScenesManager = gameScenesManager;
        }

        public event Action? Held;

        public event Action? Resumed;

        public bool IsHolding => _controller != null && !_releasing;

#if BS_1_44_1
        public bool IsPlaying => _releasing && _audio != null && _audio.state == IAudioTimeSource.State.Playing;
#else
        public bool IsPlaying => _releasing && _audio != null && _audio.state == AudioTimeSyncController.State.Playing;
#endif

        public bool IsSceneInTransition => _gameScenesManager != null && _gameScenesManager.isInTransition;

        public float CurrentSongTimeSec => _audio != null ? _audio.songTime : 0f;

        public float TimeScale => _timeScale;

        public float LevelStartRoundSec => _levelStartSongTime / _timeScale;

        public float ExpectedSongTimeSec(float roundSec) =>
            _levelStartSongTime + (_heldOffsetSec + roundSec - LevelStartRoundSec) * _timeScale;

        public void Arm() => _armed = true;

        public void ReleaseAtRoundTime(float roundSec)
        {
            if (_controller == null || _releasing)
            {
                return;
            }

            _releasing = true;
            _armed = false;
            float deltaSec = Math.Max(-LevelStartRoundSec, roundSec - LevelStartRoundSec);
            _log.Info($"Releasing song start ({deltaSec * 1000f:+0;-0;0} ms from level start).");

            // StartSong/SeekTo take real seconds relative to the level's own start position
            // (AudioTimeSyncController: songTime = startSongTime + offset * timeScale).
            _controller.StartSong(_heldOffsetSec + deltaSec);
        }

        public void Resync(float roundSec)
        {
            if (_controller == null)
            {
                return;
            }

            float deltaSec = Math.Max(-LevelStartRoundSec, roundSec - LevelStartRoundSec);
            _controller.SeekTo(_heldOffsetSec + deltaSec);
            _log.Info($"Resynchronized to {roundSec:F2} s after the start.");
        }

        public void ReturnToMenu()
        {
            if (_returningToMenu)
            {
                return;
            }

            _returningToMenu = true;
            _armed = false;
            if (_returnToMenu != null)
            {
                _log.Info("Returning to lobby (round ended on server).");
                _returnToMenu.ReturnToMenu();
            }
            else
            {
                _log.Warn("IReturnToMenuController was not bound; cannot force return to lobby.");
            }
        }

        public float? DriftSec(float roundSec)
        {
#if BS_1_44_1
            if (!_releasing || _audio == null || _audio.state != IAudioTimeSource.State.Playing)
#else
            if (!_releasing || _audio == null || _audio.state != AudioTimeSyncController.State.Playing)
#endif
            {
                return null;
            }

            // StartSong/SeekTo(offset) sets _songTime = _startSongTime + offset * timeScale and shifts
            // _audioSource.time by +(_songTimeOffset + _audioLatency); Update() subtracts that same
            // offset + latency back out so songTime itself stays aligned with the round clock regardless
            // of each player's audio latency calibration or the map's songTimeOffset.
            float expected = _levelStartSongTime + (_heldOffsetSec + roundSec - LevelStartRoundSec) * _timeScale;
            return (_audio.songTime - expected) / _timeScale;
        }

        /// <summary>Hooks the pause controller of this level (called once the scene exists).</summary>
        internal void AttachPauseController()
        {
            if (_pause != null)
            {
                return;
            }

            _pause = UnityEngine.Object.FindObjectOfType<PauseController>();
            if (_pause != null)
            {
                _pause.didResumeEvent += OnResumed;
            }
        }

        public void Dispose()
        {
            if (_pause != null)
            {
                _pause.didResumeEvent -= OnResumed;
            }
        }

        private void OnResumed() => Resumed?.Invoke();

        /// <summary>
        /// Reads where this level's audio starts. A practice start begins
        /// PracticeSettings.kDelayBeforeStart (1 s) before the chosen position, so it
        /// must be read from the controller instead of assumed.
        /// </summary>
        private void ReadLevelStart()
        {
            AudioTimeSyncController? audio = UnityEngine.Object.FindObjectOfType<AudioTimeSyncController>();
            _audio = audio;
            _levelStartSongTime = audio != null ? audio.startSongTime : 0f;
            _timeScale = audio != null && audio.timeScale > 0f ? audio.timeScale : 1f;
        }

        /// <summary>Called by the patch; returns true if the start was held.</summary>
        internal bool TryHold(GameSongController controller, float songTimeOffset)
        {
            if (!_armed || _releasing)
            {
                return false;
            }

            _controller = controller;
            _heldOffsetSec = songTimeOffset;
            ReadLevelStart();
            AttachPauseController();
            _log.Info("Level ready, holding the song for the synchronized start.");
            Held?.Invoke();
            return true;
        }
    }
}
