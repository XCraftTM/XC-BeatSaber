#nullable enable
using System;
using System.Reflection;
using SiraUtil.Logging;
using XC.Multiplayer.Game.Abstractions;

namespace XC.Multiplayer.Game.V1_40_8.ModAdapters
{
    /// <summary>
    /// Opens BetterSongSearch from the lobby to download songs without leaving the room.
    /// Optional: without BSS the lobby simply shows no button.
    /// </summary>
    /// <remarks>
    /// Target   : BetterSongSearch.UI.Manager.ShowFlow(bool immediately) (internal static), BetterSongSearch 0.8.1
    /// Purpose  : BSS presents its flow coordinator on the youngest active one (the XC lobby)
    ///            and dismisses back to it, refreshing SongCore if something was downloaded.
    /// Verified : BetterSongSearch 0.8.1 on 1.40.8 (reflection, no compile-time reference).
    /// On update: If the type or method disappears, the button stays hidden and a warning is logged.
    /// </remarks>
    internal sealed class BetterSongSearchAdapter : ISongBrowserMod
    {
        private const string ManagerType = "BetterSongSearch.UI.Manager, BetterSongSearch";
        private const string ShowMethod = "ShowFlow";

        private readonly SiraLog _log;
        private readonly MethodInfo? _show;

        public BetterSongSearchAdapter(SiraLog log)
        {
            _log = log;
            Type? manager = Type.GetType(ManagerType, false);
            _show = manager?.GetMethod(ShowMethod, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(bool) }, null);
            if (manager != null && _show == null)
            {
                _log.Warn("BetterSongSearch found, but Manager.ShowFlow(bool) is missing (BSS update?); no lobby button.");
            }
        }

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
    }
}
