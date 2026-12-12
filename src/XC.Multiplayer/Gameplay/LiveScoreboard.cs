#nullable enable
using System.Linq;
using System.Text;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.FloatingScreen;
using TMPro;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Floating panel left of the track that shows the live ranking of the round.
    /// </summary>
    internal sealed class LiveScoreboard : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float RefreshIntervalSec = 0.25f;
        private const float FontSize = 3.8f;
        private static readonly Vector2 ScreenSize = new Vector2(58f, 46f);
        private static readonly Vector2 TextSize = new Vector2(54f, 42f);

        // Left of the notes, slightly turned towards the player, out of the way of the sabers.
        private static readonly Vector3 ScreenPosition = new Vector3(-2.4f, 1.6f, 3.0f);
        private static readonly Quaternion ScreenRotation = Quaternion.Euler(0f, -35f, 0f);

        private readonly MultiplayerSession _session;
        private readonly LiveRankingDisplays _displays;
        private bool _wanted;
        private float _createAfter;

        // Counters+ starts its counters a moment after the level; the panel waits that long.
        private const float CounterGraceSec = 1f;
        private FloatingScreen? _screen;
        private TextMeshProUGUI? _text;
        private float _nextRefreshTime;

        public LiveScoreboard(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, LiveRankingDisplays displays) : base(state)
        {
            _session = session;
            _displays = displays;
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
            _screen = FloatingScreen.CreateFloatingScreen(ScreenSize, false, ScreenPosition, ScreenRotation);
            _screen.name = "XC.Multiplayer.LiveScoreboard";
            if (_session.Round?.IsSpectating == true)
            {
                GameObject? rig = GameObject.Find(Game.V1_40_8.SpectatorView.RigObjectName);
                if (rig != null)
                {
                    _screen.transform.SetParent(rig.transform, false);
                    _screen.transform.localPosition = ScreenPosition;
                    _screen.transform.localRotation = ScreenRotation;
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
