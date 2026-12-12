#nullable enable
using BeatSaberMarkupLanguage.FloatingScreen;
using HMUI;
using IPA.Utilities;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Config;
using XC.Multiplayer.Session;
using XC.Multiplayer.UI;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Spectator level (#3): hides the local sabers, moves the spectator's VR camera rig around
    /// the watched player's platform (Right / Left / Back / POV), and shows the floating control panel.
    /// </summary>
    /// <remarks>
    /// Verified: 1.40.8. Sabers: SaberModelController objects (model and trail of each saber)
    /// are deactivated; the Saber logic stays untouched. Camera rig wraps PlayerTransforms._originTransform
    /// (preserving VRCenterAdjust's local room offset) just like Beat Saber's MultiplayerSpectatorController.
    /// </remarks>
    internal sealed class SpectatorView : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        internal const string RigObjectName = "XC.Multiplayer.SpectatorRig";

        private const float HideIntervalSec = 0.5f;
        private const float HideWindowSec = 5f;
        private static readonly Vector2 PanelSize = new Vector2(138f, 12f);
        private static readonly Vector3 PanelLocalPosition = new Vector3(0f, 0.9f, 1.6f);
        private static readonly Quaternion PanelLocalRotation = Quaternion.Euler(35f, 0f, 0f);

        private readonly MultiplayerSession _session;
        private readonly SpectatorControlsViewController _controls;
        private FloatingScreen? _panel;
        private GameObject? _rig;
        private Transform? _origin;
        private Transform? _originalOriginParent;
        private SpectateViewMode? _appliedView;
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
            if (!_spectating)
            {
                return;
            }

            EnsureRigAttached();
            ApplyViewIfChanged();

            // Saber models can be created shortly after scene start, so scan only during the initial window.
            if (Time.unscaledTime >= _stopScanningAt || Time.unscaledTime < _nextHideTime)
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
            _appliedView = null;
            _panel = FloatingScreen.CreateFloatingScreen(PanelSize, false, PanelLocalPosition, PanelLocalRotation);
            _panel.name = "XC.Multiplayer.SpectatorControls";
            _panel.SetRootViewController(_controls, ViewController.AnimationType.None);
            EnsureRigAttached();
            ApplyViewIfChanged();
        }

        protected override void OnModuleDisabled()
        {
            _spectating = false;
            _appliedView = null;
            if (_origin != null && _rig != null && _origin.parent == _rig.transform)
            {
                _origin.SetParent(_originalOriginParent, false);
            }

            _origin = null;
            _originalOriginParent = null;

            if (_panel != null)
            {
                Object.Destroy(_panel.gameObject);
                _panel = null;
            }

            if (_rig != null)
            {
                Object.Destroy(_rig);
                _rig = null;
            }
        }

        private void EnsureRigAttached()
        {
            if (_rig != null)
            {
                return;
            }

            Transform? origin = null;
            PlayerTransforms? pt = Object.FindObjectOfType<PlayerTransforms>();
            if (pt != null)
            {
                origin = FieldAccessor<PlayerTransforms, Transform>.Get(pt, "_originTransform");
            }

            if (origin == null && Camera.main != null)
            {
                origin = Camera.main.transform.parent;
            }

            if (origin == null)
            {
                return;
            }

            _origin = origin;
            _originalOriginParent = origin.parent;
            _rig = new GameObject(RigObjectName);
            _rig.transform.SetParent(_originalOriginParent, false);
            _rig.transform.localPosition = Vector3.zero;
            _rig.transform.localRotation = Quaternion.identity;
            _origin.SetParent(_rig.transform, false);

            if (_panel != null)
            {
                _panel.transform.SetParent(_rig.transform, false);
                _panel.transform.localPosition = PanelLocalPosition;
                _panel.transform.localRotation = PanelLocalRotation;
            }
        }

        private void ApplyViewIfChanged()
        {
            if (_rig == null)
            {
                return;
            }

            SpectateViewMode view = _session.Config.SpectateView;
            if (_appliedView == view)
            {
                return;
            }

            _appliedView = view;
            (Vector3 pos, Quaternion rot) = RigPoseFor(view);
            _rig.transform.localPosition = pos;
            _rig.transform.localRotation = rot;
        }

        internal static (Vector3 Position, Quaternion Rotation) RigPoseFor(SpectateViewMode view) => view switch
        {
            SpectateViewMode.FromLeft => (new Vector3(-1.85f, 0f, -0.75f), Quaternion.Euler(0f, 35f, 0f)),
            SpectateViewMode.Behind => (new Vector3(0f, 0f, -1.75f), Quaternion.identity),
            SpectateViewMode.Pov => (Vector3.zero, Quaternion.identity),
            _ => (new Vector3(1.85f, 0f, -0.75f), Quaternion.Euler(0f, -35f, 0f)),
        };
    }
}
