#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BeatSaberMarkupLanguage;
using HMUI;
using SiraUtil.Logging;
using TMPro;
using UnityEngine;
using VRUIControls;
using XC.Multiplayer.Config;
using XC.Multiplayer.Gameplay;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>Empty center view controller so the forward Solo stage view stays 100% unobstructed.</summary>
    internal sealed class XcBlankViewController : ViewController { }

    /// <summary>
    /// Transitions the player into Beat Saber's real Solo gameplay environment (TutorialEnvironment)
    /// while keeping MenuCore UI active — just like Counters+ — so players can see the exact
    /// placement of the live scoreboard (including Floor presets and relative X/Y/Z offsets)
    /// alongside vanilla Combo, Multiplier, and Energy HUD reference guides.
    /// </summary>
    internal sealed class XcScoreboardPreviewFlowCoordinator : FlowCoordinator
    {
        private static readonly FieldInfo? NeverUnloadScenesField = typeof(GameScenesManager)
            .GetField("_neverUnloadScenes", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo? TutorialSetupField = typeof(MenuTransitionsHelper)
            .GetField("_tutorialScenesTransitionSetupData", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly HashSet<string> VrImportantTutorialObjects = new HashSet<string>
        {
            "EventSystem",
            "ControllerLeft",
            "ControllerRight",
        };

        private MultiplayerSession _session = null!;
        private SiraLog _log = null!;
        private GameScenesManager _gameScenesManager = null!;
        private MenuTransitionsHelper _menuTransitionsHelper = null!;
        private MenuEnvironmentManager _menuEnvironmentManager = null!;
        private FadeInOutController _fadeInOutController = null!;
        private VRInputModule _vrInputModule = null!;
        private PlayerDataModel _playerDataModel = null!;
        private MenuShockwave? _menuShockwave;
        private SongPreviewPlayer? _songPreviewPlayer;
#if BS_1_44_1
        private EnvironmentsListModel? _environmentsListModel;
#endif
        private XcScoreboardPreviewViewController _editorView = null!;
        private XcBlankViewController _blankView = null!;

        private FlowCoordinator? _parentFlow;
        private Action? _onClosed;
        private HashSet<string>? _persistentScenes;
        private bool _transitionedToSolo;
        private bool _exiting;
        private bool _disabledShockwave;
        private bool _disabledVrInputModule;

        private GameObject? _scoreboardPreview;
        private TextMeshProUGUI? _scoreboardPreviewText;
        private readonly List<GameObject> _hudGuides = new List<GameObject>();

        [Inject]
        public void Construct(
            MultiplayerSession session,
            SiraLog log,
            GameScenesManager gameScenesManager,
            MenuTransitionsHelper menuTransitionsHelper,
            MenuEnvironmentManager menuEnvironmentManager,
            FadeInOutController fadeInOutController,
            VRInputModule vrInputModule,
            PlayerDataModel playerDataModel,
            XcScoreboardPreviewViewController editorView,
            XcBlankViewController blankView,
            [InjectOptional] MenuShockwave? menuShockwave = null,
            [InjectOptional] SongPreviewPlayer? songPreviewPlayer = null
#if BS_1_44_1
            , [InjectOptional] EnvironmentsListModel? environmentsListModel = null
#endif
        )
        {
            _session = session;
            _log = log;
            _gameScenesManager = gameScenesManager;
            _menuTransitionsHelper = menuTransitionsHelper;
            _menuEnvironmentManager = menuEnvironmentManager;
            _fadeInOutController = fadeInOutController;
            _vrInputModule = vrInputModule;
            _playerDataModel = playerDataModel;
            _editorView = editorView;
            _blankView = blankView;
            _menuShockwave = menuShockwave;
            _songPreviewPlayer = songPreviewPlayer;
#if BS_1_44_1
            _environmentsListModel = environmentsListModel;
#endif
        }

        public bool IsOpen => _parentFlow != null;

        public void Open(Action? onClosed = null)
        {
            if (_parentFlow != null || _exiting || isInTransition)
            {
                return;
            }
            if (_session.Room != null)
            {
                _log.Warn("Solo stage preview cannot be opened while connected to a multiplayer room.");
                return;
            }

            FlowCoordinator active = BeatSaberUI.MainFlowCoordinator;
            while (active.childFlowCoordinator != null)
            {
                active = active.childFlowCoordinator;
            }
            if (active == this || active.isInTransition)
            {
                return;
            }

            _parentFlow = active;
            _onClosed = onClosed;
            _exiting = false;
            _editorView.SetDockSilent(ScoreboardPreviewDock.Left);
            active.PresentFlowCoordinator(this, BeginSoloSceneTransition, ViewController.AnimationDirection.Horizontal, immediately: false);
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                _editorView.PoseChanged += RefreshScoreboardPreview;
                _editorView.DockChanged += ApplyDock;
                _editorView.HudGuidesChanged += SetHudGuidesVisible;
                _editorView.DoneRequested += HandleDoneRequested;
            }

            if (addedToHierarchy)
            {
                showBackButton = true;
                SetTitle("Scoreboard Placement");
                ProvideInitialViewControllers(_blankView, _editorView, null, null, null);
            }

            _editorView.RefreshFromConfig();
            RefreshScoreboardPreview();
            RebuildHudGuides();
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
        {
            if (removedFromHierarchy)
            {
                DestroyPreviewObjects();
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            Close();
        }

        private void HandleDoneRequested()
        {
            Close();
        }

        public void Close()
        {
            if (_exiting || _parentFlow == null)
            {
                return;
            }
            _exiting = true;
            DestroyPreviewObjects();

            FlowCoordinator parent = _parentFlow;
            Action? closed = _onClosed;
            _parentFlow = null;
            _onClosed = null;

            parent.DismissFlowCoordinator(
                this,
                ViewController.AnimationDirection.Horizontal,
                () => TransitionBackToMenu(closed),
                immediately: true);
        }

        private void ApplyDock(ScoreboardPreviewDock dock)
        {
            if (isInTransition) return;
            SetLeftScreenViewController(dock == ScoreboardPreviewDock.Left ? _editorView : null, ViewController.AnimationType.None);
            SetBottomScreenViewController(dock == ScoreboardPreviewDock.Bottom ? _editorView : null, ViewController.AnimationType.None);
            SetRightScreenViewController(dock == ScoreboardPreviewDock.Right ? _editorView : null, ViewController.AnimationType.None);
        }

        private void BeginSoloSceneTransition()
        {
            if (_transitionedToSolo || _exiting)
            {
                return;
            }

            try
            {
                var persistent = NeverUnloadScenesField?.GetValue(_gameScenesManager) as HashSet<string>;
                var tutorialSetup = TutorialSetupField?.GetValue(_menuTransitionsHelper) as TutorialScenesTransitionSetupDataSO;
                if (persistent == null || tutorialSetup == null)
                {
                    _log.Warn("Solo stage preview unavailable (scene transition fields missing); using in-menu stage.");
                    return;
                }

                _persistentScenes = persistent;
                _persistentScenes.Add("MenuCore");

#if BS_1_44_1
                if (_environmentsListModel == null)
                {
                    _persistentScenes.Remove("MenuCore");
                    _log.Warn("Solo stage preview unavailable (EnvironmentsListModel missing on 1.44.1).");
                    return;
                }
                tutorialSetup.Init(
                    _playerDataModel.playerData.playerSpecificSettings,
                    _environmentsListModel,
                    new GameplayAdditionalInformation());
#else
                tutorialSetup.Init(_playerDataModel.playerData.playerSpecificSettings);
#endif

                _transitionedToSolo = true;
                _menuEnvironmentManager.ShowEnvironmentType(MenuEnvironmentManager.MenuEnvironmentType.None);

                _gameScenesManager.PushScenes(tutorialSetup, 0.25f, null, _ =>
                {
                    try
                    {
                        if (_exiting) return;
                        GameObject? tutorialRoot = GameObject.Find("TutorialGameplay");
                        if (_menuEnvironmentManager != null && _menuEnvironmentManager.transform.root != null)
                        {
                            _menuEnvironmentManager.transform.root.gameObject.SetActive(true);
                        }
                        if (_menuShockwave != null && _menuShockwave.gameObject.activeSelf)
                        {
                            _menuShockwave.gameObject.SetActive(false);
                            _disabledShockwave = true;
                        }
                        _songPreviewPlayer?.CrossfadeToDefault();

                        bool isFpfc = IsFpfcActive();
                        if (tutorialRoot != null)
                        {
                            DisableNonImportantChildren(
                                tutorialRoot.transform,
                                tutorialRoot.transform,
                                isFpfc ? Array.Empty<string>() : (IEnumerable<string>)VrImportantTutorialObjects);
                        }

                        if (!isFpfc)
                        {
                            if (_vrInputModule != null && _vrInputModule.gameObject.activeSelf)
                            {
                                _vrInputModule.gameObject.SetActive(false);
                                _disabledVrInputModule = true;
                            }
                        }
                        else if (_vrInputModule != null)
                        {
                            _vrInputModule.enabled = true;
                        }

                        RefreshScoreboardPreview();
                        RebuildHudGuides();
                        _log.Info("Entered Solo stage preview environment for live scoreboard placement.");
                    }
                    catch (Exception ex)
                    {
                        _log.Warn($"Solo stage preview setup failed: {ex.Message}");
                    }
                });
            }
            catch (Exception ex)
            {
                _log.Warn($"Failed to push Solo stage preview scene: {ex.Message}");
                _persistentScenes?.Remove("MenuCore");
                _transitionedToSolo = false;
            }
        }

        private void TransitionBackToMenu(Action? closed)
        {
            try
            {
                if (_disabledVrInputModule && _vrInputModule != null)
                {
                    _vrInputModule.gameObject.SetActive(true);
                    _disabledVrInputModule = false;
                }
                if (_disabledShockwave && _menuShockwave != null)
                {
                    _menuShockwave.gameObject.SetActive(true);
                    _disabledShockwave = false;
                }

                if (!_transitionedToSolo)
                {
                    _exiting = false;
                    closed?.Invoke();
                    return;
                }

                _transitionedToSolo = false;
                _gameScenesManager.PopScenes(0.25f, null, _ =>
                {
                    try
                    {
                        _persistentScenes?.Remove("MenuCore");
                        _menuEnvironmentManager?.ShowEnvironmentType(MenuEnvironmentManager.MenuEnvironmentType.Default);
                        _fadeInOutController?.FadeIn();
                        _songPreviewPlayer?.CrossfadeToDefault();
                    }
                    catch (Exception ex)
                    {
                        _log.Warn($"Solo stage preview restore warning: {ex.Message}");
                    }
                    finally
                    {
                        _exiting = false;
                        closed?.Invoke();
                    }
                });
            }
            catch (Exception ex)
            {
                _log.Warn($"Failed to pop Solo stage preview scene: {ex.Message}");
                _persistentScenes?.Remove("MenuCore");
                _menuEnvironmentManager?.ShowEnvironmentType(MenuEnvironmentManager.MenuEnvironmentType.Default);
                _exiting = false;
                closed?.Invoke();
            }
        }

        private void RefreshScoreboardPreview()
        {
            if (_session == null || _exiting) return;

            if (_session.Config.LiveRankingPosition == LiveRankingPosition.Off)
            {
                if (_scoreboardPreview != null)
                {
                    Destroy(_scoreboardPreview);
                    _scoreboardPreview = null;
                    _scoreboardPreviewText = null;
                }
                return;
            }

            if (_scoreboardPreview == null || _scoreboardPreviewText == null)
            {
                (_scoreboardPreview, _scoreboardPreviewText) = LiveScoreboard.CreatePanel(
                    _session.Config,
                    "XC.Multiplayer.LiveScoreboardPreview",
                    LiveRanking.PreviewSampleText);
            }
            else
            {
                LiveScoreboard.ApplyPose(_scoreboardPreview, _scoreboardPreviewText, _session.Config);
            }
        }

        private void RebuildHudGuides()
        {
            DestroyHudGuides();
            if (!_editorView.ShowHudGuides || _exiting)
            {
                return;
            }

            // Vanilla Beat Saber HUD reference positions (muted translucent markers so you can avoid overlaps).
            SpawnHudGuide(
                "XC.Multiplayer.HudGuide.Combo",
                new Vector3(-2.45f, 1.80f, 4.10f),
                Quaternion.Euler(0f, -22f, 0f),
                new Vector2(36f, 20f),
                "<color=#7E94A888><size=75%>COMBO</size>\n<b>42</b></color>");

            SpawnHudGuide(
                "XC.Multiplayer.HudGuide.Multiplier",
                new Vector3(2.45f, 1.80f, 4.10f),
                Quaternion.Euler(0f, 22f, 0f),
                new Vector2(44f, 22f),
                "<color=#7E94A888><size=75%>MULTIPLIER / SCORE</size>\n<b>8x</b>  482,910</color>");

            SpawnHudGuide(
                "XC.Multiplayer.HudGuide.Energy",
                new Vector3(0.00f, 0.30f, 4.10f),
                Quaternion.Euler(12f, 0f, 0f),
                new Vector2(68f, 10f),
                "<color=#7E94A877><size=70%>----------  ENERGY  ----------</size></color>");
        }

        private void SpawnHudGuide(string objName, Vector3 pos, Quaternion rot, Vector2 size, string text)
        {
            (GameObject root, RectTransform rt) = LiveScoreboard.CreateOccludedCanvas(objName, size);
            root.transform.localPosition = pos;
            root.transform.localRotation = rot;
            TextMeshProUGUI label = BeatSaberUI.CreateText(rt, text, Vector2.zero, size);
            label.fontSize = 4.4f;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.raycastTarget = false;
            _hudGuides.Add(root);
        }

        private void SetHudGuidesVisible(bool visible)
        {
            if (visible)
            {
                RebuildHudGuides();
            }
            else
            {
                DestroyHudGuides();
            }
        }

        private void DestroyHudGuides()
        {
            foreach (GameObject guide in _hudGuides)
            {
                if (guide != null)
                {
                    Destroy(guide);
                }
            }
            _hudGuides.Clear();
        }

        private void DestroyPreviewObjects()
        {
            DestroyHudGuides();
            if (_scoreboardPreview != null)
            {
                Destroy(_scoreboardPreview);
                _scoreboardPreview = null;
                _scoreboardPreviewText = null;
            }
        }

        private static bool IsFpfcActive()
        {
            if (Environment.GetCommandLineArgs().Any(a => string.Equals(a, "fpfc", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--fpfc", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            return Resources.FindObjectsOfTypeAll<FirstPersonFlyingController>().Any(c => c != null && c.isActiveAndEnabled);
        }

        private static void DisableNonImportantChildren(Transform root, Transform current, IEnumerable<string> importantNames)
        {
            foreach (Transform child in current)
            {
                if (importantNames.Contains(child.name))
                {
                    Transform cursor = child;
                    while (cursor != null && cursor != root)
                    {
                        cursor.gameObject.SetActive(true);
                        cursor = cursor.parent;
                    }
                }
                else
                {
                    child.gameObject.SetActive(false);
                    DisableNonImportantChildren(root, child, importantNames);
                }
            }
        }

        private void OnDestroy()
        {
            DestroyPreviewObjects();
            if (_editorView != null)
            {
                _editorView.PoseChanged -= RefreshScoreboardPreview;
                _editorView.DockChanged -= ApplyDock;
                _editorView.HudGuidesChanged -= SetHudGuidesVisible;
                _editorView.DoneRequested -= HandleDoneRequested;
            }
        }
    }
}
