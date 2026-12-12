#nullable enable
using BeatSaberMarkupLanguage.FloatingScreen;
using HMUI;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Session;
using XC.Multiplayer.UI;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Spectator level (#3): hides the local sabers and shows the previous/next panel.
    /// The watched player's avatar is placed by the AvatarRenderer.
    /// </summary>
    /// <remarks>
    /// Verified: 1.40.8. Sabers: SaberModelController objects (model and trail of each saber)
    /// are deactivated; the Saber logic stays untouched. Zen mode removes the notes.
    /// </remarks>
    internal sealed class SpectatorView : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float HideIntervalSec = 0.5f;
        private const float HideWindowSec = 5f;
        private static readonly Vector2 PanelSize = new Vector2(114f, 12f);
        private static readonly Vector3 PanelPosition = new Vector3(0f, 0.9f, 1.6f);
        private static readonly Quaternion PanelRotation = Quaternion.Euler(35f, 0f, 0f);

        private readonly MultiplayerSession _session;
        private readonly SpectatorControlsViewController _controls;
        private FloatingScreen? _panel;
        private bool _spectating;
        private float _nextHideTime;
        private float _stopScanningAt;

        public SpectatorView(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, SpectatorControlsViewController controls) : base(state)
        {
            _session = session;
            _controls = controls;
        }

        public void Tick()
        {
            // Saber models can be created shortly after scene start, so scan only during the initial window.
            if (!_spectating || Time.unscaledTime >= _stopScanningAt || Time.unscaledTime < _nextHideTime)
            {
                return;
            }

            _nextHideTime = Time.unscaledTime + HideIntervalSec;
            // Only the own sabers (under a Saber); the other players' saber models stay.
            int hiddenOwnSabers = 0;
            foreach (SaberModelController model in Object.FindObjectsOfType<SaberModelController>())
            {
                if (model.GetComponentInParent<Saber>(true) != null)
                {
                    model.gameObject.SetActive(false);
                    hiddenOwnSabers++;
                }
            }

            if (hiddenOwnSabers >= 2)
            {
                _stopScanningAt = 0f;
            }
        }

        protected override void OnModuleEnabled()
        {
            _spectating = _session.Round?.IsSpectating == true;
            if (!_spectating)
            {
                return;
            }

            _stopScanningAt = Time.unscaledTime + HideWindowSec;
            _nextHideTime = 0f;
            _panel = FloatingScreen.CreateFloatingScreen(PanelSize, false, PanelPosition, PanelRotation);
            _panel.name = "XC.Multiplayer.SpectatorControls";
            _panel.SetRootViewController(_controls, ViewController.AnimationType.None);
        }

        protected override void OnModuleDisabled()
        {
            _spectating = false;
            if (_panel != null)
            {
                Object.Destroy(_panel.gameObject);
                _panel = null;
            }
        }
    }
}
