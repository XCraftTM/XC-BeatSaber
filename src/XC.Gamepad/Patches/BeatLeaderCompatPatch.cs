#nullable enable
using System;
using System.Reflection;
using HarmonyLib;
using XC.Gamepad.Core;
using IPALogger = IPA.Logging.Logger;

namespace XC.Gamepad.Patches
{
    /// <summary>
    /// Optional reflection-only BeatLeader compatibility:
    /// tags replays recorded while XC.Gamepad is active with HMD=<c>XC.Gamepad</c> and controller name,
    /// and exposes a scoped helper to temporarily clear <c>InputUtils.forceFPFC</c> only when custom
    /// <c>-XC_Gamepad</c> leaderboard upload testing is explicitly enabled by the user.
    /// </summary>
    internal static class BeatLeaderCompatPatch
    {
        private static FieldInfo? _forceFpfcField;
        private static FieldInfo? _replayInfoField;
        private static FieldInfo? _infoHmdField;
        private static FieldInfo? _infoControllerField;

        public static void TryApply(Harmony harmony, IPALogger logger)
        {
            try
            {
                Type? inputUtilsType = AccessTools.TypeByName("BeatLeader.Utils.InputUtils");
                if (inputUtilsType != null)
                {
                    _forceFpfcField = AccessTools.Field(inputUtilsType, "forceFPFC");
                }

                Type? enhancerType = AccessTools.TypeByName("BeatLeader.Core.Managers.ReplayEnhancer.TrackingDeviceEnhancer");
                MethodInfo? target = enhancerType != null
                    ? AccessTools.Method(enhancerType, "ProcessUnknownDevices")
                    : null;

                if (target != null)
                {
                    MethodInfo prefix = AccessTools.Method(typeof(BeatLeaderCompatPatch), nameof(ProcessUnknownDevicesPrefix));
                    harmony.Patch(target, prefix: new HarmonyMethod(prefix));
                    logger.Info("XC.Gamepad: BeatLeader TrackingDeviceEnhancer integration enabled.");
                }
            }
            catch (Exception ex)
            {
                logger.Warn($"XC.Gamepad: Optional BeatLeader integration skipped: {ex.Message}");
            }
        }

        /// <summary>
        /// Temporarily sets <c>BeatLeader.Utils.InputUtils.forceFPFC = false</c> and returns a restore token.
        /// Only called when the user explicitly opted into custom <c>-XC_Gamepad</c> leaderboard testing.
        /// </summary>
        public static IDisposable? TemporarilyClearForceFpfc()
        {
            if (_forceFpfcField == null)
            {
                return null;
            }

            try
            {
                object? previous = _forceFpfcField.GetValue(null);
                _forceFpfcField.SetValue(null, (bool?)false);
                return new RestoreToken(_forceFpfcField, previous);
            }
            catch
            {
                return null;
            }
        }

        private static bool ProcessUnknownDevicesPrefix(object? replay)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (replay == null || runtime == null || !runtime.IsActive)
            {
                return true;
            }

            try
            {
                _replayInfoField ??= AccessTools.Field(replay.GetType(), "info");
                object? info = _replayInfoField?.GetValue(replay);
                if (info == null)
                {
                    return true;
                }

                _infoHmdField ??= AccessTools.Field(info.GetType(), "hmd");
                _infoControllerField ??= AccessTools.Field(info.GetType(), "controller");

                _infoHmdField?.SetValue(info, "XC.Gamepad");
                _infoControllerField?.SetValue(info, runtime.ActiveControllerLabel);
                return false;
            }
            catch
            {
                // Best-effort metadata tagging only.
                return true;
            }
        }

        private sealed class RestoreToken : IDisposable
        {
            private readonly FieldInfo _field;
            private readonly object? _previous;
            private bool _disposed;

            public RestoreToken(FieldInfo field, object? previous)
            {
                _field = field;
                _previous = previous;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                try
                {
                    _field.SetValue(null, _previous);
                }
                catch
                {
                    // Ignore on teardown.
                }
            }
        }
    }
}
