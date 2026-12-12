#nullable enable
using System;
using IPA.Utilities;
using SiraUtil.Affinity;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.UI;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8.Patches
{
    /// <summary>
    /// Multiplayer levels use the game's own pause menu, but the level keeps running: the
    /// song, notes and score go on (like the vanilla multiplayer), only the sabers are off
    /// while the menu is open. Restart is hidden and blocked.
    /// </summary>
    /// <remarks>
    /// Target   : PauseController.Pause() (docs/game-hooks.md#h10-pause)
    /// Kind     : Prefix replacing the method while <see cref="KeepLevelRunning"/>: the vanilla body
    ///            minus IGamePause.Pause (stops song/audio/score) and Hide/PauseAllBeatmapObjects.
    ///            Continue goes through the vanilla handlers (GamePause.WillResume/Resume are no-ops
    ///            when the game was not paused; didResumeEvent still fires cleanly after the resume animation).
    /// Target   : PauseMenuManager.RestartButtonPressed() (private; also the R key) – Prefix, skipped.
    /// Verified : 1.40.8 (PauseController._paused/_pauseChangedStateTime/_pauseMenuManager,
    ///            PauseMenuManager._restartButton, SaberManager.disableSabers)
    /// </remarks>
    internal sealed class PausePatch : IAffinity, ILevelPause, IDisposable
    {
        private readonly IXcModuleState<MultiplayerModule> _state;
        private readonly SaberManager _sabers;
        private readonly MultiplayerSession? _session;
        private readonly SiraLog _log;
        private PauseController? _controller;

        public PausePatch(IXcModuleState<MultiplayerModule> state, SaberManager sabers, SiraLog log, [InjectOptional] MultiplayerSession? session = null)
        {
            _state = state;
            _sabers = sabers;
            _session = session;
            _log = log;
        }

        public bool KeepLevelRunning { get; set; }

        private bool Active => _state.IsEnabled && KeepLevelRunning;

        [AffinityPrefix]
        [AffinityPatch(typeof(PauseController), nameof(PauseController.Pause))]
        private bool BeforePause(PauseController __instance)
        {
            if (!Active)
            {
                return true;
            }

            if (FieldAccessor<PauseController, PauseController.PauseState>.Get(__instance, "_paused") == PauseController.PauseState.Paused)
            {
                return false;
            }

            FieldAccessor<PauseController, float>.Set(__instance, "_pauseChangedStateTime", Time.realtimeSinceStartup);
            FieldAccessor<PauseController, PauseController.PauseState>.Set(__instance, "_paused", PauseController.PauseState.Paused);
            PauseMenuManager menu = FieldAccessor<PauseController, PauseMenuManager>.Get(__instance, "_pauseMenuManager");
            Button? restart = FieldAccessor<PauseMenuManager, Button>.Get(menu, "_restartButton");
            if (restart != null)
            {
                restart.gameObject.SetActive(false);
            }

            _sabers.disableSabers = true;
            menu.ShowMenu();
            if (_controller != __instance)
            {
                DetachController();
                _controller = __instance;
                __instance.didResumeEvent += OnResumed;
                __instance.didReturnToMenuEvent += OnResumed;
            }

            _log.Info("Multiplayer pause menu shown (the song keeps running).");
            return false;
        }

        public void Dispose() => DetachController();

        /// <summary>PauseMenuManager.Start (first ShowMenu) shows the restart button again per its init data.</summary>
        [AffinityPostfix]
        [AffinityPatch(typeof(PauseMenuManager), "Start")]
        private void AfterMenuStart(PauseMenuManager __instance)
        {
            if (Active)
            {
                Button? restart = FieldAccessor<PauseMenuManager, Button>.Get(__instance, "_restartButton");
                if (restart != null)
                {
                    restart.gameObject.SetActive(false);
                }
            }
        }

        [AffinityPrefix]
        [AffinityPatch(typeof(PauseMenuManager), "RestartButtonPressed")]
        private bool BeforeRestart() => !Active;

        private void DetachController()
        {
            if (_controller != null)
            {
                _controller.didResumeEvent -= OnResumed;
                _controller.didReturnToMenuEvent -= OnResumed;
                _controller = null;
            }
        }

        private void OnResumed()
        {
            if (_session?.Round?.IsSpectating != true)
            {
                _sabers.disableSabers = false;
            }

            _log.Info("Multiplayer pause menu closed.");
        }
    }
}
