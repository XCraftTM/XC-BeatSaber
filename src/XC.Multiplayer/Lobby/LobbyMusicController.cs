#nullable enable
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// #4: while a round runs without the local player, the menu plays the round's song
    /// at the same position the players hear it.
    /// </summary>
    internal sealed class LobbyMusicController : XcModuleBehaviour<MultiplayerModule>, Zenject.ITickable
    {
        private const float MillisecondsPerSecond = 1000f;
        private const float CheckIntervalSec = 0.5f;

        private readonly MultiplayerSession _session;
        private readonly ILobbyMusic _music;
        private readonly SiraLog _log;
        private long _playingRoundStartMs;
        private bool _active;
        private float _nextCheckTime;

        public LobbyMusicController(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILobbyMusic music, SiraLog log)
            : base(state)
        {
            _session = session;
            _music = music;
            _log = log;
        }

        public void Tick()
        {
            // Polled instead of event driven: right after joining, the clock is not yet
            // synchronized and no session event fires once it is.
            if (!_active || UnityEngine.Time.unscaledTime < _nextCheckTime)
            {
                return;
            }

            _nextCheckTime = UnityEngine.Time.unscaledTime + CheckIntervalSec;
            Update();
        }

        protected override void OnModuleEnabled() => _active = true;

        protected override void OnModuleDisabled()
        {
            _active = false;
            StopMusic();
        }

        private void Update()
        {
            RoomModel? room = _session.Room;
            bool shouldPlay = room != null && room.Phase == RoomPhase.Playing && _session.Round == null && !_session.IsInLevel
                && room.Selection != null && room.RoundStartTimeServerMs > 0 && _session.Config.LobbyMusicVolume > 0f
                && room.Selection.SongSpeed == SongSpeed.Normal   // other speeds would need pitch-correct playback
                && _session.Connection?.Clock.IsSynchronized == true;

            if (!shouldPlay)
            {
                StopMusic();
                return;
            }

            if (_playingRoundStartMs != room!.RoundStartTimeServerMs)
            {
                _playingRoundStartMs = room.RoundStartTimeServerMs;
                _ = StartMusicAsync(room.Selection!, room.RoundStartTimeServerMs);
            }
        }

        private async System.Threading.Tasks.Task StartMusicAsync(LevelSelection selection, long roundStartMs)
        {
            float positionSec = (_session.ServerTimeMs - roundStartMs) / MillisecondsPerSecond;
            if (positionSec < 0f)
            {
                positionSec = 0f;
            }

            bool playing = await _music.PlayAsync(selection.Level, positionSec, _session.Config.LobbyMusicVolume);
            _log.Info(playing
                ? $"Lobby music: playing {selection.SongName} at {positionSec:F1} s."
                : $"Lobby music: {selection.SongName} is not available locally.");
        }

        private void StopMusic()
        {
            if (_playingRoundStartMs != 0)
            {
                _playingRoundStartMs = 0;
                _music.Stop();
            }
        }
    }
}
