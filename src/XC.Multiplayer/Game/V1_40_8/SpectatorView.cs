#nullable enable
using System;
using System.Reflection;
using BeatSaberMarkupLanguage.FloatingScreen;
using HMUI;
using IPA.Utilities;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.EventSystems;
using VRUIControls;
using XC.Core.Api;
using XC.Multiplayer.Config;
using XC.Multiplayer.Session;
using XC.Multiplayer.UI;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Spectator level (#3): disables local sabers, enables VR laser pointers for clicking
    /// spectator UI, moves the spectator's VR camera rig around the watched player's platform
    /// (Right / Left / Back / POV), and shows the floating control panel.
    /// </summary>
    /// <remarks>
    /// Verified: 1.40.8. Sabers: SaberManager.disableSabers = true plus SaberModelController
    /// fallback hiding. Laser pointers: gameplay VRInputModule / VRPointer + EventSystem activated
    /// while spectating and restored on exit. Camera rig wraps PlayerTransforms._originTransform
    /// (preserving VRCenterAdjust's local room offset) just like Beat Saber's MultiplayerSpectatorController.
    /// </remarks>
    internal sealed class SpectatorView : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        internal const string RigObjectName = "XC.Multiplayer.SpectatorRig";

        private const float HideIntervalSec = 0.5f;
        private const float HideWindowSec = 5f;
        private static readonly Vector2 PanelSize = new Vector2(138f, 12f);
        private static readonly Vector3 PanelLocalPosition = new Vector3(0f, 0.55f, 1.75f);
        private static readonly Quaternion PanelLocalRotation = Quaternion.Euler(42f, 0f, 0f);

        private static readonly MethodInfo? CreateLaserPointersMethod =
            typeof(VRPointer).GetMethod("CreateLaserPointers", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo? EnabledLastSelectedPointerMethod =
            typeof(VRPointer).GetMethod("ShowLastSelectedPointer", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? typeof(VRPointer).GetMethod("EnabledLastSelectedPointer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo? HideLaserPointersAndCursorsMethod =
            typeof(VRPointer).GetMethod("HideLaserPointersAndCursors", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly MultiplayerSession _session;
        private readonly SpectatorControlsViewController _controls;
        private readonly SaberManager? _saberManager;
        private readonly PauseMenuManager? _pauseMenuManager;
        private readonly GameScenesManager? _gameScenesManager;
        private readonly DiContainer? _container;
        private readonly SiraLog _log;

        private FloatingScreen? _panel;
        private GameObject? _rig;
        private Transform? _origin;
        private Transform? _originalOriginParent;
        private SpectateViewMode? _appliedView;
        private bool _spectating;
        private bool _disabledLocalSabers;
        private float _nextHideTime;
        private float _stopScanningAt;

        // Captured gameplay pointer state so exiting spectating leaves normal gameplay untouched.
        private bool _pointersCaptured;
        private VRInputModule? _vrInputModule;
        private VRPointer? _vrPointer;
        private EventSystem? _eventSystem;
        private VRController? _leftController;
        private VRController? _rightController;
        private Transform? _menuControllers;
        private Transform? _menuControllersOriginalParent;
        private Vector3 _menuControllersOriginalLocalPos;
        private Quaternion _menuControllersOriginalLocalRot;
        private bool _menuControllersReparented;
        private Transform? _eventSystemOriginalParent;
        private bool _eventSystemLifted;
        private bool _vrInputModuleGoWasActive;
        private bool _vrInputModuleWasEnabled;
        private bool _eventSystemWasEnabled;
        private bool _vrPointerWasEnabled;
        private bool _menuControllersWasActive;
        private bool _leftControllerWasActive;
        private bool _leftControllerWasEnabled;
        private bool _rightControllerWasActive;
        private bool _rightControllerWasEnabled;

        public SpectatorView(IXcModuleState<MultiplayerModule> state, MultiplayerSession session,
            SpectatorControlsViewController controls, SiraLog log,
            [InjectOptional] SaberManager? saberManager = null,
            [InjectOptional] PauseMenuManager? pauseMenuManager = null,
            [InjectOptional] GameScenesManager? gameScenesManager = null,
            [InjectOptional] DiContainer? container = null) : base(state)
        {
            _session = session;
            _controls = controls;
            _log = log;
            _saberManager = saberManager;
            _pauseMenuManager = pauseMenuManager;
            _gameScenesManager = gameScenesManager;
            _container = container;
        }

        public void Tick()
        {
            if (!_spectating)
            {
                return;
            }

            if (_saberManager != null && _saberManager.enabled)
            {
                _saberManager.disableSabers = true;
                _disabledLocalSabers = true;
            }

            EnsureRigAttached();
            ApplyViewIfChanged();
            if (_gameScenesManager == null || !_gameScenesManager.isInTransition)
            {
                EnsurePointersActive();
            }

            // Saber models can be created shortly after scene start, so scan only during the initial window.
            if (Time.unscaledTime >= _stopScanningAt || Time.unscaledTime < _nextHideTime)
            {
                return;
            }

            _nextHideTime = Time.unscaledTime + HideIntervalSec;
            // Only the own sabers (under a Saber); the other players' saber models stay.
            int hiddenOwnSabers = 0;
            foreach (SaberModelController model in UnityEngine.Object.FindObjectsOfType<SaberModelController>())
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

            if (_saberManager != null)
            {
                _saberManager.disableSabers = true;
                _disabledLocalSabers = true;
            }

            _stopScanningAt = Time.unscaledTime + HideWindowSec;
            _nextHideTime = 0f;
            _appliedView = null;
            _panel = FloatingScreen.CreateFloatingScreen(PanelSize, false, PanelLocalPosition, PanelLocalRotation);
            _panel.name = "XC.Multiplayer.SpectatorControls";
            EnsurePanelRaycaster(_panel);
            _panel.SetRootViewController(_controls, ViewController.AnimationType.None);
            EnsureRigAttached();
            ApplyViewIfChanged();
        }

        protected override void OnModuleDisabled()
        {
            _spectating = false;
            _appliedView = null;
            RestorePointers();

            if (_disabledLocalSabers && _saberManager != null)
            {
                _saberManager.disableSabers = false;
            }

            _disabledLocalSabers = false;

            if (_origin != null && _rig != null && _origin.parent == _rig.transform)
            {
                _origin.SetParent(_originalOriginParent, false);
            }

            _origin = null;
            _originalOriginParent = null;

            if (_panel != null)
            {
                UnityEngine.Object.Destroy(_panel.gameObject);
                _panel = null;
            }

            if (_rig != null)
            {
                UnityEngine.Object.Destroy(_rig);
                _rig = null;
            }
        }

        private void EnsurePanelRaycaster(FloatingScreen panel)
        {
            try
            {
                VRGraphicRaycaster? raycaster = panel.GetComponent<VRGraphicRaycaster>();
                if (raycaster == null && _container != null)
                {
                    raycaster = _container.InstantiateComponent<VRGraphicRaycaster>(panel.gameObject);
                }

                if (raycaster != null && _container != null)
                {
                    PhysicsRaycasterWithCache? physics = FieldAccessor<VRGraphicRaycaster, PhysicsRaycasterWithCache>.Get(raycaster, "_physicsRaycaster");
                    if (physics == null)
                    {
                        _container.Inject(raycaster);
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"Spectator panel raycaster setup warning: {ex.Message}");
            }
        }

        private void EnsurePointersActive()
        {
            if (_gameScenesManager != null && _gameScenesManager.isInTransition)
            {
                return;
            }

            try
            {
                if (_vrInputModule == null)
                {
                    _vrInputModule = FindGameplayVrInputModule();
                    if (_vrInputModule == null)
                    {
                        return;
                    }

                    _vrPointer = FieldAccessor<VRInputModule, VRPointer>.Get(_vrInputModule, "_vrPointer") ?? _vrInputModule.GetComponent<VRPointer>();
                    _eventSystem = _vrInputModule.GetComponent<EventSystem>();
                    if (_eventSystem == null && EventSystem.current != null
                        && EventSystem.current.gameObject.scene == _vrInputModule.gameObject.scene)
                    {
                        _eventSystem = EventSystem.current;
                    }

                    if (_vrPointer != null)
                    {
                        _leftController = FieldAccessor<VRPointer, VRController>.Get(_vrPointer, "_leftVRController");
                        _rightController = FieldAccessor<VRPointer, VRController>.Get(_vrPointer, "_rightVRController");
                    }

                    _menuControllers = ResolveMenuControllersTransform();
                    CaptureInitialPointerState();
                }

                if (_menuControllers != null)
                {
                    // Parent under _origin (not _rig) so VRCenterAdjust room offset applies equally
                    // to the HMD and laser hands; skip if inside PauseMenu's animated hierarchy.
                    if (!_menuControllersReparented && _origin != null
                        && _menuControllers != _origin && _menuControllers != _originalOriginParent
                        && !_menuControllers.IsChildOf(_origin) && !_origin.IsChildOf(_menuControllers)
                        && !IsInsidePauseAnimatedHierarchy(_menuControllers))
                    {
                        _menuControllersOriginalParent = _menuControllers.parent;
                        _menuControllersOriginalLocalPos = _menuControllers.localPosition;
                        _menuControllersOriginalLocalRot = _menuControllers.localRotation;
                        _menuControllers.SetParent(_origin, false);
                        _menuControllersReparented = true;
                    }

                    if (!_menuControllers.gameObject.activeSelf)
                    {
                        _menuControllers.gameObject.SetActive(true);
                    }
                }

                if (_leftController != null)
                {
                    if (!_leftController.gameObject.activeSelf)
                    {
                        _leftController.gameObject.SetActive(true);
                    }

                    _leftController.enabled = true;
                }

                if (_rightController != null)
                {
                    if (!_rightController.gameObject.activeSelf)
                    {
                        _rightController.gameObject.SetActive(true);
                    }

                    _rightController.enabled = true;
                }

                if (!_vrInputModule.gameObject.activeSelf)
                {
                    _vrInputModule.gameObject.SetActive(true);
                }

                if (!_vrInputModule.enabled)
                {
                    _vrInputModule.enabled = true;
                }

                if (_eventSystem != null && !_eventSystem.enabled)
                {
                    _eventSystem.enabled = true;
                }

                LiftEventSystemOutOfPauseMenu();

                if (_vrPointer != null)
                {
                    if (!_vrPointer.enabled)
                    {
                        _vrPointer.enabled = true;
                    }

                    EnsureLaserPointersCreatedAndVisible(_vrPointer);
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"Spectator VR pointer activation warning: {ex.Message}");
            }
        }

        /// <summary>
        /// Makes the gameplay event system active in the hierarchy while spectating.
        /// </summary>
        /// <remarks>
        /// EventSystem, VRInputModule and VRPointer share one object inside the pause menu, whose root is
        /// inactive unless the game is paused. Inactive in hierarchy, the EventSystem never updates: the
        /// lasers show, but nothing is hovered or clicked. Its position does not matter, so it is moved to
        /// the scene root for the time we spectate.
        /// </remarks>
        private void LiftEventSystemOutOfPauseMenu()
        {
            if (_eventSystem == null || _eventSystemLifted || _eventSystem.gameObject.activeInHierarchy)
            {
                return;
            }

            _eventSystemOriginalParent = _eventSystem.transform.parent;
            _eventSystem.transform.SetParent(null, false);
            _eventSystemLifted = true;
            _log.Info($"Spectator EventSystem lifted out of the inactive pause menu (activeInHierarchy={_eventSystem.gameObject.activeInHierarchy}).");
        }

        private void EnsureLaserPointersCreatedAndVisible(VRPointer vrPointer)
        {
            bool hasLasers = FieldAccessor<VRPointer, bool>.Get(vrPointer, "_hasLaserPointers");
            if (!hasLasers && CreateLaserPointersMethod != null)
            {
                object? created = CreateLaserPointersMethod.Invoke(vrPointer, null);
                if (created is bool ok)
                {
                    FieldAccessor<VRPointer, bool>.Set(vrPointer, "_hasLaserPointers", ok);
                    hasLasers = ok;
                }
            }

            if (!hasLasers)
            {
                return;
            }

            VRLaserPointer? activeLaser = FieldAccessor<VRPointer, VRLaserPointer>.Get(vrPointer, "_laserPointer");
            if ((activeLaser == null || !activeLaser.gameObject.activeSelf) && EnabledLastSelectedPointerMethod != null)
            {
                EnabledLastSelectedPointerMethod.Invoke(vrPointer, null);
            }
        }

        private void CaptureInitialPointerState()
        {
            if (_pointersCaptured || _vrInputModule == null)
            {
                return;
            }

            _pointersCaptured = true;
            _vrInputModuleGoWasActive = _vrInputModule.gameObject.activeSelf;
            _vrInputModuleWasEnabled = _vrInputModule.enabled;
            _eventSystemWasEnabled = _eventSystem != null && _eventSystem.enabled;
            _vrPointerWasEnabled = _vrPointer != null && _vrPointer.enabled;
            _menuControllersWasActive = _menuControllers != null && _menuControllers.gameObject.activeSelf;
            _leftControllerWasActive = _leftController != null && _leftController.gameObject.activeSelf;
            _leftControllerWasEnabled = _leftController != null && _leftController.enabled;
            _rightControllerWasActive = _rightController != null && _rightController.gameObject.activeSelf;
            _rightControllerWasEnabled = _rightController != null && _rightController.enabled;
        }

        private void RestorePointers()
        {
            if (!_pointersCaptured)
            {
                return;
            }

            try
            {
                if (_vrPointer != null && !_vrPointerWasEnabled)
                {
                    HideLaserPointersAndCursorsMethod?.Invoke(_vrPointer, null);
                    _vrPointer.enabled = false;
                }

                if (_menuControllers != null)
                {
                    if (_menuControllersReparented)
                    {
                        _menuControllers.SetParent(_menuControllersOriginalParent, false);
                        _menuControllers.localPosition = _menuControllersOriginalLocalPos;
                        _menuControllers.localRotation = _menuControllersOriginalLocalRot;
                    }

                    _menuControllers.gameObject.SetActive(_menuControllersWasActive);
                }

                if (_leftController != null)
                {
                    _leftController.enabled = _leftControllerWasEnabled;
                    _leftController.gameObject.SetActive(_leftControllerWasActive);
                }

                if (_rightController != null)
                {
                    _rightController.enabled = _rightControllerWasEnabled;
                    _rightController.gameObject.SetActive(_rightControllerWasActive);
                }

                if (_eventSystem != null)
                {
                    _eventSystem.enabled = _eventSystemWasEnabled;
                    if (_eventSystemLifted && _eventSystemOriginalParent != null)
                    {
                        _eventSystem.transform.SetParent(_eventSystemOriginalParent, false);
                    }
                }

                if (_vrInputModule != null)
                {
                    _vrInputModule.enabled = _vrInputModuleWasEnabled;
                    _vrInputModule.gameObject.SetActive(_vrInputModuleGoWasActive);
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"Spectator VR pointer restore warning: {ex.Message}");
            }
            finally
            {
                _pointersCaptured = false;
                _menuControllersReparented = false;
                _eventSystemLifted = false;
                _eventSystemOriginalParent = null;
                _vrInputModule = null;
                _vrPointer = null;
                _eventSystem = null;
                _leftController = null;
                _rightController = null;
                _menuControllers = null;
                _menuControllersOriginalParent = null;
            }
        }

        private VRInputModule? FindGameplayVrInputModule()
        {
            if (_pauseMenuManager == null && _origin == null)
            {
                return null;
            }

            VRInputModule[] all = Resources.FindObjectsOfTypeAll<VRInputModule>();
            for (int i = 0; i < all.Length; i++)
            {
                VRInputModule candidate = all[i];
                if (candidate == null)
                {
                    continue;
                }

                UnityEngine.SceneManagement.Scene scene = candidate.gameObject.scene;
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    continue;
                }

                if (string.Equals(scene.name, "MenuCore", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(scene.name, "MainMenu", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (FieldAccessor<VRInputModule, VRPointer>.Get(candidate, "_vrPointer") == null && candidate.GetComponent<VRPointer>() == null)
                {
                    continue;
                }

                if ((_pauseMenuManager != null && scene == _pauseMenuManager.gameObject.scene)
                    || (_origin != null && scene == _origin.gameObject.scene))
                {
                    return candidate;
                }
            }

            return null;
        }

        private bool IsInsidePauseAnimatedHierarchy(Transform target)
        {
            if (_pauseMenuManager == null)
            {
                return false;
            }

            Transform? pauseContainer = FieldAccessor<PauseMenuManager, Transform>.Get(_pauseMenuManager, "_pauseContainerTransform");
            if (pauseContainer != null && target.IsChildOf(pauseContainer))
            {
                return true;
            }

            PauseAnimationController? pauseAnimation = FieldAccessor<PauseMenuManager, PauseAnimationController>.Get(_pauseMenuManager, "_pauseAnimationController");
            return pauseAnimation != null && target.IsChildOf(pauseAnimation.transform);
        }

        private Transform? ResolveMenuControllersTransform()
        {
            if (_leftController != null && _rightController != null && _leftController.transform.parent == _rightController.transform.parent)
            {
                Transform? sharedParent = _leftController.transform.parent;
                if (sharedParent != null && sharedParent != _origin)
                {
                    return sharedParent;
                }
            }

            return _pauseMenuManager != null ? _pauseMenuManager.transform.Find("MenuControllers") : null;
        }

        private void EnsureRigAttached()
        {
            if (_rig != null)
            {
                return;
            }

            Transform? origin = null;
            PlayerTransforms? pt = UnityEngine.Object.FindObjectOfType<PlayerTransforms>();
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
            SpectateViewMode.FromLeft => (new Vector3(-2.15f, 0f, -1.25f), Quaternion.Euler(0f, 38f, 0f)),
            SpectateViewMode.Behind => (new Vector3(0.25f, 0f, -2.35f), Quaternion.Euler(0f, -4f, 0f)),
            SpectateViewMode.Pov => (Vector3.zero, Quaternion.identity),
            _ => (new Vector3(2.15f, 0f, -1.25f), Quaternion.Euler(0f, -38f, 0f)),
        };
    }
}
