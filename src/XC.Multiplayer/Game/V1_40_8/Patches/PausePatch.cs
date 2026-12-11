#nullable enable
using System;
using IPA.Utilities;
using SiraUtil.Affinity;
using SiraUtil.Logging;
using UnityEngine;
using UnityEngine.UI;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;

namespace XC.Multiplayer.Game.V1_40_8.Patches
{
    /// <summary>
    /// Multiplayer levels use the game's own pause menu, but the level keeps running:
    /// song, notes, score AND sabers stay active while the menu is open (so the player can
    /// keep slicing notes), and unpausing closes the menu instantly without the solo 1-second
    /// resume countdown/animation. Restart is hidden and blocked.
    /// </summary>
    /// <remarks>
    /// Target   : PauseController.Pause() (docs/game-hooks.md#h10-pause)
    /// Kind     : Prefix replacing the method while <see cref="KeepLevelRunning"/>: shows the pause menu
    ///            without calling IGamePause.Pause, Hide/PauseAllBeatmapObjects, or disabling sabers.
    /// Target   : PauseAnimationController.StartResumeFromPauseAnimation() – Postfix fast-forwarding
    ///            the animator so unpausing finishes immediately with zero 1-second wait.
    /// Target   : PauseMenuManager.RestartButtonPressed() (private; also the R key) – Prefix, skipped.
    /// Verified : 1.40.8 (PauseController._paused/_pauseChangedStateTime/_pauseMenuManager,
    ///            PauseMenuManager._restartButton/_disabledInteractionRemainingTime,
    ///            PauseAnimationController._animator/StartResumeFromPauseAnimation/ResumeFromPauseAnimationDidFinish)
    /// </remarks>
    internal sealed class PausePatch : IAffinity, ILevelPause, IDisposable
    {
        private readonly IXcModuleState<MultiplayerModule> _state;
        private readonly SiraLog _log;
        private PauseController? _controller;

        public PausePatch(IXcModuleState<MultiplayerModule> state, SiraLog log)
        {
            _state = state;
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

            // Keep sabers enabled so the player can keep hitting notes while the pause menu is visible.
            menu.ShowMenu();
            FieldAccessor<PauseMenuManager, float>.Set(menu, "_disabledInteractionRemainingTime", 0f);
            if (_controller != __instance)
            {
                DetachController();
                _controller = __instance;
                __instance.didResumeEvent += OnResumed;
                __instance.didReturnToMenuEvent += OnResumed;
            }

            _log.Info("Multiplayer pause menu shown (song and sabers keep running).");
            return false;
        }

        /// <summary>Skips the solo 1-second resume animation so unpausing in multiplayer is instant.</summary>
        [AffinityPostfix]
        [AffinityPatch(typeof(PauseAnimationController), nameof(PauseAnimationController.StartResumeFromPauseAnimation))]
        private void AfterStartResumeAnimation(PauseAnimationController __instance)
        {
            if (!Active)
            {
                return;
            }

            Animator? animator = FieldAccessor<PauseAnimationController, Animator>.Get(__instance, "_animator");
            if (animator != null)
            {
                animator.Update(10f);
            }

            if (_controller != null
                && FieldAccessor<PauseController, PauseController.PauseState>.Get(_controller, "_paused") != PauseController.PauseState.Playing)
            {
                __instance.ResumeFromPauseAnimationDidFinish();
            }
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
            _log.Info("Multiplayer pause menu closed.");
        }
    }
}
