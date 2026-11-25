#nullable enable
using System;
using System.Reflection;
using HarmonyLib;
using SiraUtil.Logging;
using TMPro;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Game.V1_40_8.Ui;

namespace XC.Multiplayer.Game.V1_40_8.ModAdapters
{
    /// <summary>
    /// Opens BetterSongSearch from the lobby to download songs without leaving the room.
    /// While the XC lobby is shown, BSS's "Play" becomes "Select": it closes BSS and XC opens
    /// its song browser with that song (the room then plays it like any other choice).
    /// Optional: without BSS the lobby simply shows no button.
    /// </summary>
    /// <remarks>
    /// Targets  : BetterSongSearch.UI.Manager.ShowFlow(bool) (open),
    ///            BetterSongSearch.UI.SelectedSongView.PlaySong(SongSearchSong) (Prefix: select instead of play),
    ///            BetterSongSearch.UI.SelectedSongView.SetIsDownloaded(bool, bool) (Postfix: button text),
    ///            BetterSongSearch.UI.BSSFlowCoordinator.Close(bool, bool) and .downloadHistoryView (static field),
    ///            BetterSongSearch.Util.SongSearchSong.GetCustomLevelIdString().
    ///            All internal (BetterSongSearch 0.8.1).
    /// Kind     : Reflection + direct Harmony (Affinity needs the types at compile time, impossible for
    ///            internal types of an optional mod; same reasoning as IntroSkipAdapter). The Harmony
    ///            methods are static and read static fields.
    /// Verified : BetterSongSearch 0.8.1 on 1.40.8.
    /// On update: Missing members → no button or plain BSS behaviour, logged as a warning.
    /// BSS keeps its own "Play" when it was opened anywhere else (the XC lobby is not shown then).
    /// </remarks>
    internal sealed class BetterSongSearchAdapter : ISongBrowserMod, IDisposable
    {
        private const string Assembly = "BetterSongSearch";
        private const string HarmonyId = "XC.Multiplayer.BetterSongSearchAdapter";
        private const string SelectText = "Select";

        // Static by necessity: read by the static Harmony methods (AGENTS.md exception).
        private static VanillaUiGuard? _guard;
        private static SiraLog? _staticLog;
        private static BetterSongSearchAdapter? _current;
        private static MethodInfo? _close;
        private static MethodInfo? _levelIdOf;
        private static FieldInfo? _downloadHistory;
        private static PropertyInfo? _hasUnloaded;

        private readonly SiraLog _log;
        private readonly MethodInfo? _show;
        private readonly Harmony? _harmony;

        public BetterSongSearchAdapter(SiraLog log, VanillaUiGuard guard)
        {
            _log = log;
            Type? manager = Type.GetType($"BetterSongSearch.UI.Manager, {Assembly}", false);
            _show = manager?.GetMethod("ShowFlow", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(bool) }, null);
            if (manager == null)
            {
                return;   // not installed
            }

            if (_show == null)
            {
                _log.Warn("BetterSongSearch found, but Manager.ShowFlow(bool) is missing (BSS update?); no lobby button.");
                return;
            }

            _guard = guard;
            _staticLog = log;
            _current = this;
            _harmony = TryPatchSelect();
        }

        public event Action<string>? LevelChosen;

        public bool IsAvailable => _show != null;

        public void Open()
        {
            try
            {
                _show?.Invoke(null, new object[] { false });
                _log.Info("BetterSongSearch opened from the lobby.");
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not open BetterSongSearch: {ex.InnerException?.Message ?? ex.Message}");
            }
        }

        public void Dispose()
        {
            _harmony?.UnpatchSelf();
            if (_current == this)
            {
                _current = null;
            }
        }

        private Harmony? TryPatchSelect()
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type? view = Type.GetType($"BetterSongSearch.UI.SelectedSongView, {Assembly}", false);
            Type? flow = Type.GetType($"BetterSongSearch.UI.BSSFlowCoordinator, {Assembly}", false);
            Type? song = Type.GetType($"BetterSongSearch.Util.SongSearchSong, {Assembly}", false)
                ?? view?.GetMethod("PlaySong", Any)?.GetParameters()[0].ParameterType;
            MethodInfo? play = view?.GetMethod("PlaySong", Any);
            MethodInfo? setDownloaded = view?.GetMethod("SetIsDownloaded", Any);
            _close = flow?.GetMethod("Close", Any);
            _levelIdOf = song?.GetMethod("GetCustomLevelIdString", Any);
            _downloadHistory = flow?.GetField("downloadHistoryView", Any);
            _hasUnloaded = _downloadHistory?.FieldType.GetProperty("hasUnloadedDownloads", Any);
            if (play == null || setDownloaded == null || _close == null || _levelIdOf == null)
            {
                _log.Warn("BetterSongSearch: Play/Close not found (BSS update?); its Play button keeps the BSS behaviour.");
                return null;
            }

            var harmony = new Harmony(HarmonyId);
            harmony.Patch(play, prefix: new HarmonyMethod(typeof(BetterSongSearchAdapter).GetMethod(nameof(BeforePlaySong), BindingFlags.Static | BindingFlags.NonPublic)));
            harmony.Patch(setDownloaded, postfix: new HarmonyMethod(typeof(BetterSongSearchAdapter).GetMethod(nameof(AfterSetIsDownloaded), BindingFlags.Static | BindingFlags.NonPublic)));
            _log.Info("BetterSongSearch adapter active (Select in the XC lobby).");
            return harmony;
        }

        private static bool InXcLobby => _guard?.XcLobbyActive == true && _current != null;

        private static bool BeforePlaySong(object __instance, ref object? songToPlay)
        {
            if (!InXcLobby)
            {
                return true;
            }

            try
            {
                object? song = songToPlay ?? Traverse.Create(__instance).Field("selectedSong").GetValue();
                if (song == null)
                {
                    return true;
                }

                // Fresh downloads first: BSS reloads the songs and calls PlaySong again afterwards.
                object? history = _downloadHistory?.GetValue(null);
                if (history != null && _hasUnloaded?.GetValue(history) is true)
                {
                    return true;
                }

                string levelId = (string)_levelIdOf!.Invoke(song, null);
                _close!.Invoke(null, new object[] { true, true });
                _staticLog?.Info($"BetterSongSearch: {levelId} selected for the XC room.");
                _current!.LevelChosen?.Invoke(levelId);
                return false;
            }
            catch (Exception ex)
            {
                _staticLog?.Warn($"BetterSongSearch select failed, using its Play: {ex.Message}");
                return true;
            }
        }

        private static void AfterSetIsDownloaded(object __instance)
        {
            if (!InXcLobby)
            {
                return;
            }

            if (Traverse.Create(__instance).Field("playButton").GetValue() is Component button)
            {
                TMP_Text? text = button.GetComponentInChildren<TMP_Text>(true);
                if (text != null)
                {
                    text.text = SelectText;
                }

                if (button is UnityEngine.UI.Selectable selectable)
                {
                    selectable.interactable = true;
                }
            }
        }
    }
}
