#nullable enable
using System;
using System.Reflection;
using HarmonyLib;
using IPA.Loader;
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;

namespace XC.Multiplayer.Game.V1_40_8.ModAdapters
{
    /// <summary>
    /// Soft-disables IntroSkip in XC rounds whose rules forbid it: its gameplay installer
    /// is skipped, so no skip prompt and no skipping happen. Outside XC, IntroSkip works
    /// as usual.
    /// </summary>
    /// <remarks>
    /// Target   : IntroSkip.Installers.IntroSkipGameInstaller.InstallBindings()  (IntroSkip 4.0.6, internal type)
    /// Kind     : Prefix (direct Harmony)
    /// Purpose  : Room rules (#5) without forcing friends to uninstall IntroSkip.
    /// Verified : 1.40.8 with IntroSkip 4.0.6
    /// On update: The type may be renamed; then IsAvailable becomes false, XC reports
    ///            IntroSkip normally and the server blocks ready instead (safe fallback).
    /// Why Harmony instead of Affinity: Affinity needs typeof(target) at compile time,
    /// which is impossible for an internal type of an optional mod. Harmony patches by
    /// name at runtime. The prefix reads a static flag because Harmony prefixes are static.
    /// </remarks>
    internal sealed class IntroSkipAdapter : ISoftDisableAdapter, IDisposable
    {
        private const string TargetTypeName = "IntroSkip.Installers.IntroSkipGameInstaller";
        private const string HarmonyId = "XC.Multiplayer.IntroSkipAdapter";

        // Static by necessity: read by the static Harmony prefix (AGENTS.md exception).
        private static volatile bool _neutralized;
        private static IXcModuleState<MultiplayerModule>? _state;
        private static SiraLog? _staticLog;

        private readonly Harmony? _harmony;

        public IntroSkipAdapter(IXcModuleState<MultiplayerModule> state, SiraLog log)
        {
            try
            {
                Type? target = PluginManager.GetPluginFromId(ModId)?.Assembly?.GetType(TargetTypeName);
                MethodInfo? method = target?.GetMethod("InstallBindings", BindingFlags.Instance | BindingFlags.Public);
                if (method == null)
                {
                    log.Debug("IntroSkip not installed (or changed): no soft-disable.");
                    return;
                }

                _state = state;
                _staticLog = log;
                _harmony = new Harmony(HarmonyId);
                _harmony.Patch(method, prefix: new HarmonyMethod(typeof(IntroSkipAdapter).GetMethod(nameof(BeforeInstallBindings), BindingFlags.Static | BindingFlags.NonPublic)));
                IsAvailable = true;
                log.Info("IntroSkip soft-disable adapter is active.");
            }
            catch (Exception ex)
            {
                log.Warn($"IntroSkip soft-disable adapter disabled ({ex.Message}).");
            }
        }

        public string ModId => "IntroSkip";

        public bool IsAvailable { get; }

        public bool Neutralized
        {
            get => _neutralized;
            set => _neutralized = value;
        }

        public void Dispose()
        {
            _harmony?.UnpatchSelf();
            _neutralized = false;
            _state = null;
            _staticLog = null;
        }

        private static bool BeforeInstallBindings()
        {
            bool active = _neutralized && _state?.IsEnabled == true;
            if (active)
            {
                _staticLog?.Info("IntroSkip skipped for this level (forbidden by the XC room).");
            }

            return !active;
        }
    }
}
