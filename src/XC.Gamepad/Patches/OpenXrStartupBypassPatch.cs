#nullable enable
using System;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using XC.Gamepad.Core;
using IPALogger = IPA.Logging.Logger;

namespace XC.Gamepad.Patches
{
    /// <summary>
    /// Allows Beat Saber (<c>1.40.8</c> &amp; <c>1.44.1</c>) to boot cleanly into the Main Menu without a
    /// VR headset and without requiring the <c>fpfc</c> launch flag when XC.Gamepad is active.
    /// Scoped strictly to startup scene transition methods; completely inert in VR.
    /// </summary>
    internal static class OpenXrStartupBypassPatch
    {
        private static int _bypassDepth;

        public static void TryApply(Harmony harmony, IPALogger logger)
        {
            try
            {
                // 1. Scoped OpenXRRuntime.name bypass ONLY while inside Beat Saber's startup transition check.
                Type? openXrRuntimeType = AccessTools.TypeByName("UnityEngine.XR.OpenXR.OpenXRRuntime");
                MethodInfo? getName = openXrRuntimeType != null
                    ? AccessTools.PropertyGetter(openXrRuntimeType, "name")
                    : null;
                if (getName != null)
                {
                    harmony.Patch(
                        getName,
                        postfix: new HarmonyMethod(AccessTools.Method(typeof(OpenXrStartupBypassPatch), nameof(OpenXrRuntimeNamePostfix))));
                }

                // 2. Beat Saber 1.40.8: PCAppInit.TransitionToNextScene + DefaultScenesTransitionsFromInit.TransitionToNextScene
                Type? pcAppInitType = AccessTools.TypeByName("PCAppInit");
                MethodInfo? pcTransition = pcAppInitType != null
                    ? AccessTools.Method(pcAppInitType, "TransitionToNextScene")
                    : null;
                if (pcTransition != null)
                {
                    harmony.Patch(
                        pcTransition,
                        prefix: new HarmonyMethod(AccessTools.Method(typeof(OpenXrStartupBypassPatch), nameof(StartupTransitionPrefix))),
                        finalizer: new HarmonyMethod(AccessTools.Method(typeof(OpenXrStartupBypassPatch), nameof(StartupTransitionFinalizer))));
                    logger.Info("XC.Gamepad: OpenXR startup check bypass armed (PCAppInit).");
                }

                Type? defaultTransitionsType = AccessTools.TypeByName("DefaultScenesTransitionsFromInit");
                MethodInfo? defaultTransition = defaultTransitionsType != null
                    ? AccessTools.Method(defaultTransitionsType, "TransitionToNextScene")
                    : null;
                if (defaultTransition != null)
                {
                    harmony.Patch(
                        defaultTransition,
                        prefix: new HarmonyMethod(AccessTools.Method(typeof(OpenXrStartupBypassPatch), nameof(SkipHealthWarning140Prefix))));
                }

                // 3. Beat Saber 1.44.1: BeatSaberInit.TransitionToNextSceneAsync + InitialDestinationResolver.PresentHealthWarningAsync
                Type? bsInitType = AccessTools.TypeByName("BeatSaberInit");
                MethodInfo? bsTransition = bsInitType != null
                    ? AccessTools.Method(bsInitType, "TransitionToNextSceneAsync")
                    : null;
                if (bsTransition != null)
                {
                    harmony.Patch(
                        bsTransition,
                        prefix: new HarmonyMethod(AccessTools.Method(typeof(OpenXrStartupBypassPatch), nameof(StartupTransitionPrefix))),
                        finalizer: new HarmonyMethod(AccessTools.Method(typeof(OpenXrStartupBypassPatch), nameof(StartupTransitionFinalizer))));
                    logger.Info("XC.Gamepad: OpenXR startup check bypass armed (BeatSaberInit).");
                }

                Type? destResolverType = AccessTools.TypeByName("InitialDestinationResolver");
                MethodInfo? healthWarnAsync = destResolverType != null
                    ? AccessTools.Method(destResolverType, "PresentHealthWarningAsync")
                    : null;
                if (healthWarnAsync != null)
                {
                    harmony.Patch(
                        healthWarnAsync,
                        prefix: new HarmonyMethod(AccessTools.Method(typeof(OpenXrStartupBypassPatch), nameof(SkipHealthWarning144Prefix))));
                }
            }
            catch (Exception ex)
            {
                logger.Warn($"XC.Gamepad: OpenXR startup bypass patch skipped: {ex.Message}");
            }
        }

        private static void StartupTransitionPrefix(out bool __state)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime != null && runtime.IsActive)
            {
                _bypassDepth++;
                __state = true;
            }
            else
            {
                __state = false;
            }
        }

        private static void StartupTransitionFinalizer(bool __state)
        {
            if (__state && _bypassDepth > 0)
            {
                _bypassDepth--;
            }
        }

        private static void OpenXrRuntimeNamePostfix(ref string __result)
        {
            if (_bypassDepth <= 0 || !string.IsNullOrEmpty(__result))
            {
                return;
            }

            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime != null && runtime.IsActive)
            {
                __result = "XC.Gamepad";
            }
        }

        private static void SkipHealthWarning140Prefix(
            ref bool goStraightToMenu,
            bool goStraightToEditor,
            bool goToRecordingToolScene)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime != null && runtime.IsActive && !goStraightToEditor && !goToRecordingToolScene)
            {
                goStraightToMenu = true;
            }
        }

        private static bool SkipHealthWarning144Prefix(ref Task __result)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime != null && runtime.IsActive)
            {
                __result = Task.CompletedTask;
                return false;
            }

            return true;
        }
    }
}
