#nullable enable
using CountersPlus.Counters.Custom;
using TMPro;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Gameplay;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8.ModAdapters
{
    /// <summary>
    /// The live ranking of a multiplayer round as a Counters+ counter: position, distance
    /// and canvas are set in the Counters+ settings ("XC Live"). While it is enabled, the
    /// floating XC scoreboard stays hidden.
    /// </summary>
    /// <remarks>
    /// Target   : Counters+ custom counter API (CountersPlus.Counters.Custom.BasicCustomCounter,
    ///            CanvasUtility.CreateTextFromSettings), registered in manifest.json
    ///            ("features" → "CountersPlus.CustomCounter"). Counters+ 2.3.11 (built for 1.40.0).
    /// Purpose  : Configurable placement of the live ranking (#Live-Scores).
    /// Verified : 1.40.8 with Counters+ 2.3.11.
    /// On update: Only Counters+ loads this type (by name from the manifest); without Counters+
    ///            it is never touched, so XC runs without it. This file is only compiled when
    ///            Counters+.dll is present at build time (see the csproj).
    /// </remarks>
    internal sealed class CountersPlusLiveCounter : BasicCustomCounter, ITickable
    {
        private const float RefreshIntervalSec = 0.25f;
        private const float FontSize = 2.6f;

        [Inject]
        private readonly IXcModuleState<MultiplayerModule> _state = null!;

        [Inject]
        private readonly MultiplayerSession _session = null!;

        [Inject]
        private readonly LiveRankingDisplays _displays = null!;

        [Inject]
        private readonly SiraUtil.Logging.SiraLog _log = null!;

        private TMP_Text? _text;
        private float _nextRefresh;

        public override void CounterInit()
        {
            if (!_state.IsEnabled || _session.Round == null)
            {
                return;   // normal solo level or module disabled: nothing to show
            }

            _displays.CounterActive = true;
            _text = CanvasUtility.CreateTextFromSettings(Settings);
            _text.fontSize = FontSize;
            _text.alignment = TextAlignmentOptions.Top;
            _text.text = LiveRanking.Build(_session, withHeader: true);
            _log.Info($"Live ranking shown as Counters+ counter ({Settings.Position}).");
        }

        public override void CounterDestroy()
        {
            _displays.CounterActive = false;
            _text = null;
        }

        public void Tick()
        {
            if (_text == null || !_state.IsEnabled || Time.unscaledTime < _nextRefresh)
            {
                return;
            }

            _nextRefresh = Time.unscaledTime + RefreshIntervalSec;
            _text.text = LiveRanking.Build(_session, withHeader: true);
        }
    }
}
