#nullable enable
using System.Text;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.FloatingScreen;
using HMUI;
using TMPro;
using UnityEngine;
using XC.Core.Api;
using XC.Voice.Config;
using XC.Voice.Session;
using Zenject;

namespace XC.Voice.UI
{
    /// <summary>
    /// Minimal floating voice indicator shown when <see cref="VoiceConfig.ShowHudIndicator"/> is enabled and connected.
    /// In Menu/Lobby it includes a single clickable Mute/Unmute button; in Gameplay it is a lightweight non-interactive
    /// text overlay that never blocks sabers or raycasts.
    /// </summary>
    internal sealed class VoiceHudIndicator : XcModuleBehaviour<VoiceModule>, ITickable
    {
        private const float RefreshIntervalSec = 0.15f;
        private const float GameplayFontSize = 3.1f;
        private const int MaxDisplayedSpeakers = 4;
        private const int MaxPeerNameChars = 18;

        private static readonly Vector2 MenuHudSize = new Vector2(46f, 26f);
        private static readonly Vector3 MenuHudPosition = new Vector3(2.20f, 2.08f, 2.95f);
        private static readonly Quaternion MenuHudRotation = Quaternion.Euler(0f, 30f, 0f);

        private static readonly Vector2 GameplayHudSize = new Vector2(48f, 24f);
        private static readonly Vector2 GameplayTextMargin = new Vector2(44f, 22f);
        private static readonly Vector3 GameplayHudPosition = new Vector3(2.25f, 2.15f, 3.0f);
        private static readonly Quaternion GameplayHudRotation = Quaternion.Euler(0f, 30f, 0f);

        private readonly VoiceSession _session;
        private readonly bool _isGameplay;
        private readonly DiContainer? _container;

        private FloatingScreen? _screen;
        private VoiceHudViewController? _menuHudView;
        private TextMeshProUGUI? _gameplayText;
        private float _nextRefreshTime;

        public VoiceHudIndicator(
            IXcModuleState<VoiceModule> state,
            VoiceSession session,
            bool isGameplay,
            [InjectOptional] DiContainer? container)
            : base(state)
        {
            _session = session;
            _isGameplay = isGameplay;
            _container = container;
        }

        public void Tick()
        {
            if (!State.IsEnabled)
            {
                return;
            }

            bool shouldShow = _session.Config.ShowHudIndicator && _session.Status == VoiceConnectionStatus.Connected;
            if (!shouldShow)
            {
                DestroyScreen();
                return;
            }

            if (_screen == null)
            {
                CreateScreen();
            }

            if (Time.unscaledTime < _nextRefreshTime)
            {
                return;
            }

            _nextRefreshTime = Time.unscaledTime + RefreshIntervalSec;
            RefreshHud();
        }

        protected override void OnModuleEnabled()
        {
            _nextRefreshTime = 0f;
        }

        protected override void OnModuleDisabled() => DestroyScreen();

        private void CreateScreen()
        {
            if (_isGameplay)
            {
                _screen = FloatingScreen.CreateFloatingScreen(GameplayHudSize, false, GameplayHudPosition, GameplayHudRotation);
                _screen.name = "XC.Voice.HudIndicator.Gameplay";
                _gameplayText = BeatSaberUI.CreateText((RectTransform)_screen.transform, string.Empty, Vector2.zero, GameplayTextMargin);
                _gameplayText.fontSize = GameplayFontSize;
                _gameplayText.alignment = TextAlignmentOptions.TopRight;
                _gameplayText.richText = true;
                _gameplayText.enableWordWrapping = false;
                _gameplayText.overflowMode = TextOverflowModes.Ellipsis;
                RefreshHud();
                return;
            }

            if (_container == null)
            {
                return;
            }

            _screen = FloatingScreen.CreateFloatingScreen(MenuHudSize, false, MenuHudPosition, MenuHudRotation);
            _screen.name = "XC.Voice.HudIndicator.Menu";
            _menuHudView = _container.Resolve<VoiceHudViewController>();
            _menuHudView.MuteClicked += OnMuteClicked;
            _screen.SetRootViewController(_menuHudView, ViewController.AnimationType.None);
            RefreshHud();
        }

        private void OnMuteClicked()
        {
            _session.ToggleMute();
            _nextRefreshTime = 0f;
            RefreshHud();
        }

        private void DestroyScreen()
        {
            if (_menuHudView != null)
            {
                _menuHudView.MuteClicked -= OnMuteClicked;
                _menuHudView = null;
            }

            if (_screen != null)
            {
                Object.Destroy(_screen.gameObject);
                _screen = null;
            }

            _gameplayText = null;
        }

        private void RefreshHud()
        {
            string header = BuildHeader();
            string speakers = BuildSpeakers();

            if (_isGameplay)
            {
                if (_gameplayText == null)
                {
                    return;
                }

                _gameplayText.text = string.IsNullOrEmpty(speakers) ? header : $"{header}\n{speakers}";
                return;
            }

            if (_menuHudView == null)
            {
                return;
            }

            string muteLabel = _session.IsMuted ? "<color=#FFB74D>Unmute</color>" : "Mute";
            _menuHudView.SetState(header, muteLabel, speakers);
        }

        private string BuildHeader()
        {
            string dotColor;
            string stateLabel;
            if (_session.IsMuted)
            {
                dotColor = "#FFB74D";
                stateLabel = "MUTED";
            }
            else if (_session.Config.ActivationMode == VoiceActivationMode.Hold)
            {
                dotColor = _session.IsPushToTalkHeld ? "#00E5FF" : "#9AA5AD";
                stateLabel = _session.IsPushToTalkHeld ? "TALKING" : "PTT";
            }
            else if (_session.IsLocalSpeaking)
            {
                dotColor = "#00E5FF";
                stateLabel = "MIC";
            }
            else
            {
                dotColor = "#7CFC8A";
                stateLabel = "ON";
            }

            return $"<color={dotColor}>●</color> Voice · {stateLabel} · {_session.Peers.Count}";
        }

        private string BuildSpeakers()
        {
            var sb = new StringBuilder();
            int shown = 0;
            int hidden = 0;
            for (int i = 0; i < _session.Peers.Count; i++)
            {
                VoicePeerState peer = _session.Peers[i];
                if (peer.PeerId == _session.LocalPeerId || !_session.IsPeerSpeaking(peer.PeerId))
                {
                    continue;
                }

                if (shown < MaxDisplayedSpeakers)
                {
                    if (shown > 0)
                    {
                        sb.Append('\n');
                    }

                    string name = peer.DisplayName.Length <= MaxPeerNameChars
                        ? peer.DisplayName
                        : peer.DisplayName.Substring(0, MaxPeerNameChars - 1) + "...";
                    sb.Append("<color=#7CFC8A>></color> ");
                    sb.Append(VoiceTextSanitizer.EscapeRichText(name));
                    shown++;
                }
                else
                {
                    hidden++;
                }
            }

            if (hidden > 0)
            {
                sb.Append($"\n<color=#9AA5AD>+{hidden} more</color>");
            }

            return sb.ToString();
        }
    }
}
