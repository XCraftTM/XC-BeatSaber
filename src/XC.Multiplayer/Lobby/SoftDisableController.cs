#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Room rules (#5): neutralizes installed mods that the current room forbids and
    /// that XC can switch off itself (soft-disable adapters).
    /// </summary>
    internal sealed class SoftDisableController : XcModuleBehaviour<MultiplayerModule>
    {
        private readonly MultiplayerSession _session;
        private readonly IReadOnlyList<ISoftDisableAdapter> _adapters;
        private readonly SiraLog _log;

        public SoftDisableController(IXcModuleState<MultiplayerModule> state, MultiplayerSession session,
            List<ISoftDisableAdapter> adapters, SiraLog log) : base(state)
        {
            _session = session;
            _adapters = adapters.Where(a => a.IsAvailable).ToList();
            _log = log;
            session.SoftDisabledModIds = _adapters.Select(a => a.ModId).ToList();
        }

        protected override void OnModuleEnabled() => _session.Changed += Apply;

        protected override void OnModuleDisabled()
        {
            _session.Changed -= Apply;
            foreach (ISoftDisableAdapter adapter in _adapters)
            {
                adapter.Neutralized = false;
            }
        }

        private void Apply()
        {
            IReadOnlyList<string> forbidden = _session.Room?.ForbiddenModIds ?? Array.Empty<string>();
            foreach (ISoftDisableAdapter adapter in _adapters)
            {
                bool neutralize = forbidden.Any(id => string.Equals(id, adapter.ModId, StringComparison.OrdinalIgnoreCase));
                if (neutralize != adapter.Neutralized)
                {
                    adapter.Neutralized = neutralize;
                    _log.Info($"{adapter.ModId} {(neutralize ? "is disabled for this XC room" : "is active again")}.");
                }
            }
        }
    }
}
