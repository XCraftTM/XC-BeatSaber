#nullable enable
using System.Text;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.FloatingScreen;
using TMPro;
using UnityEngine;
using XC.Core.Api;
using XC.Voice.Session;
using Zenject;

namespace XC.Voice.UI
{
    /// <summary>
    /// Subtle floating speaker and mute indicator shown in menu and gameplay when
    /// <see cref="Config.VoiceConfig.ShowHudIndicator"/> is enabled and connected.
    /// </summary>
    internal sealed class VoiceHudIndicator : XcModuleBehaviour<VoiceModule>, ITickable
    {
        private const float RefreshIntervalSec = 0.15f;
        private const float FontSize = 3.1f;
        private const int MaxDisplayedSpeakers = 5;
        private const int MaxPeerNameChars = 18;
        private static readonly Vector2 ScreenSize = new Vector2(48f, 26f);
        private static readonly Vector2 TextMargin = new Vector2(44f, 23f);
        private static readonly Vector3 ScreenPosition = new Vector3(2.25f, 2.15f, 3.0f);
        private static readonly Quaternion ScreenRotation = Quaternion.Euler(0f, 30f, 0f);

        private readonly VoiceSession _session;
        private FloatingScreen? _screen;
        private TextMeshProUGUI? _text;
        private float _nextRefreshTime;

        public VoiceHudIndicator(IXcModuleState<VoiceModule> state, VoiceSession session) : base(state)
        {
            _session = session;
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

            if (_text == null || Time.unscaledTime < _nextRefreshTime)
            {
                return;
            }

            _nextRefreshTime = Time.unscaledTime + RefreshIntervalSec;
            _text.text = BuildText();
        }

        protected override void OnModuleEnabled()
        {
            _nextRefreshTime = 0f;
        }

        protected override void OnModuleDisabled() => DestroyScreen();

        private void CreateScreen()
        {
            _screen = FloatingScreen.CreateFloatingScreen(ScreenSize, false, ScreenPosition, ScreenRotation);
            _screen.name = "XC.Voice.HudIndicator";
            _text = BeatSaberUI.CreateText((RectTransform)_screen.transform, string.Empty, Vector2.zero, TextMargin);
            _text.fontSize = FontSize;
            _text.alignment = TextAlignmentOptions.TopRight;
            _text.richText = true;
            _text.enableWordWrapping = false;
            _text.overflowMode = TextOverflowModes.Ellipsis;
            _text.text = BuildText();
        }

        private void DestroyScreen()
        {
            if (_screen != null)
            {
                Object.Destroy(_screen.gameObject);
            }

            _screen = null;
            _text = null;
        }

        private string BuildText()
        {
            var sb = new StringBuilder();
            string headerColor = _session.IsMuted ? "#FFB74D" : "#7CFC8A";
            string micState = _session.IsMuted ? "MUTED" : (_session.IsLocalSpeaking ? "MIC" : "ON");
            sb.Append($"<color={headerColor}>●</color> Voice · {micState}");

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
                    string name = peer.DisplayName.Length <= MaxPeerNameChars
                        ? peer.DisplayName
                        : peer.DisplayName.Substring(0, MaxPeerNameChars - 1) + "…";
                    sb.Append("\n<color=#7CFC8A>></color> ");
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
