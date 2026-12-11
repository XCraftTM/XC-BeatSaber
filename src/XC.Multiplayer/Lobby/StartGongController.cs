#nullable enable
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.Lobby
{
    /// <summary>Plays the vanilla lobby gong when the final start countdown begins.</summary>
    internal sealed class StartGongController : XcModuleBehaviour<MultiplayerModule>
    {
        private readonly MultiplayerSession _session;
        private readonly ILobbySounds _sounds;
        private StartStage _lastStage;

        public StartGongController(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILobbySounds sounds) : base(state)
        {
            _session = session;
            _sounds = sounds;
        }

        protected override void OnModuleEnabled()
        {
            _lastStage = _session.Room?.StartStage ?? StartStage.None;
            _session.Changed += OnChanged;
        }

        protected override void OnModuleDisabled()
        {
            _session.Changed -= OnChanged;
            _sounds.StopStartGong();
            _lastStage = StartStage.None;
        }

        private void OnChanged()
        {
            StartStage stage = _session.Room?.StartStage ?? StartStage.None;
            if (stage == StartStage.Countdown && _lastStage != StartStage.Countdown && !_session.IsInLevel)
            {
                _sounds.PlayStartGong();
            }
            else if (stage != StartStage.Countdown && _lastStage == StartStage.Countdown)
            {
                _sounds.StopStartGong();
            }

            _lastStage = stage;
        }
    }
}
