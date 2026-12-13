#nullable enable
using System.Linq;
using System.Text;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.FloatingScreen;
using SiraUtil.Logging;
using TMPro;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Config;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Floating panel beside or above the track that shows the live ranking of the round;
    /// the player picks its place with the "Live ranking" setting.
    /// </summary>
    internal sealed class LiveScoreboard : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float RefreshIntervalSec = 0.25f;
        private const float FontSize = 3.8f;
        private static readonly Vector2 ScreenSize = new Vector2(58f, 46f);
        private static readonly Vector2 TextSize = new Vector2(54f, 42f);

        private readonly MultiplayerSession _session;
        private readonly LiveRankingDisplays _displays;
        private readonly SiraLog _log;
        private bool _wanted;
        private float _createAfter;

        // Counters+ starts its counters a moment after the level; the panel waits that long.
        private const float CounterGraceSec = 1f;
        private FloatingScreen? _screen;
        private TextMeshProUGUI? _text;
        private float _nextRefreshTime;

        public LiveScoreboard(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, LiveRankingDisplays displays, SiraLog log) : base(state)
        {
            _session = session;
            _displays = displays;
            _log = log;
        }

        public void Tick()
        {
            // Created after a short grace time: by then a Counters+ counter (if enabled) has
            // started and the floating panel is not needed.
            if (_wanted && _screen == null && !_displays.CounterActive && Time.unscaledTime >= _createAfter)
            {
                CreateScreen();
            }

            if (_text == null || Time.unscaledTime < _nextRefreshTime)
            {
                return;
            }

            _nextRefreshTime = Time.unscaledTime + RefreshIntervalSec;
            _text.text = BuildText();
        }

        protected override void OnModuleEnabled()
        {
            _wanted = _session.Round != null && _session.Room != null;   // false: a normal solo level
            _createAfter = Time.unscaledTime + CounterGraceSec;
        }

        private void CreateScreen()
        {
            LiveRankingPosition place = _session.Config.LiveRankingPosition;
            Vector3 position = LiveRankingPlacement.PositionOf(place);
            Quaternion rotation = LiveRankingPlacement.RotationOf(place);
            _screen = FloatingScreen.CreateFloatingScreen(ScreenSize, false, position, rotation);
            _screen.name = "XC.Multiplayer.LiveScoreboard";
            _log.Info($"Live ranking panel placed: {place}.");
            if (_session.Round?.IsSpectating == true)
            {
                GameObject? rig = GameObject.Find(Game.V1_40_8.SpectatorView.RigObjectName);
                if (rig != null)
                {
                    _screen.transform.SetParent(rig.transform, false);
                    _screen.transform.localPosition = position;
                    _screen.transform.localRotation = rotation;
                }
            }

            _text = BeatSaberUI.CreateText((RectTransform)_screen.transform, string.Empty, Vector2.zero, TextSize);
            _text.fontSize = FontSize;
            _text.alignment = TextAlignmentOptions.TopLeft;
            _text.enableWordWrapping = false;
            _text.overflowMode = TextOverflowModes.Ellipsis;
            _text.text = BuildText();
        }

        protected override void OnModuleDisabled()
        {
            _wanted = false;
            if (_screen != null)
            {
                Object.Destroy(_screen.gameObject);
            }

            _screen = null;
            _text = null;
        }

        private string BuildText() => LiveRanking.Build(_session, withHeader: true);
    }
}
