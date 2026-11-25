#nullable enable
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Avatars
{
    /// <summary>Streams the local pose to the room while connected (app context, Phase 5).</summary>
    internal sealed class PoseSender : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private readonly MultiplayerSession _session;
        private readonly IPoseSource _source;
        private bool _active;
        private float _nextSendTime;

        public PoseSender(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, IPoseSource source) : base(state)
        {
            _session = session;
            _source = source;
        }

        public void Tick()
        {
            if (!_active || _session.Status != SessionStatus.InRoom || Time.unscaledTime < _nextSendTime)
            {
                return;
            }

            _nextSendTime = Time.unscaledTime + 1f / Mathf.Max(1, _session.Config.PoseSendRateHz);
            if (_source.TryGetPose(out PlayerPose pose) && pose.IsValid())
            {
                _session.SendPose(pose);
            }
        }

        protected override void OnModuleEnabled() => _active = true;

        protected override void OnModuleDisabled() => _active = false;
    }
}
