#nullable enable
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.FloatingScreen;
using SiraUtil.Logging;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Pause in a multiplayer level: the song keeps running (the round stays in sync), XC
    /// shows a small menu in front of the player with *Continue* and *Menu* (leave the level).
    /// </summary>
    internal sealed class MultiplayerPauseMenu : XcModuleBehaviour<MultiplayerModule>
    {
        private const string Layout =
            "<vertical bg='round-rect-panel' pad='3' spacing='2' child-control-height='true' child-expand-height='false'>" +
            "<text text='Paused · the song keeps running' font-size='4' align='Center' />" +
            "<horizontal spacing='3' child-expand-width='false' child-align='MiddleCenter'>" +
            "<button text='Menu' on-click='menu' pref-width='26' pref-height='9' hover-hint='Leave the song (you can join again from the lobby)' />" +
            "<action-button text='Continue' on-click='continue' pref-width='26' pref-height='9' />" +
            "</horizontal></vertical>";

        private static readonly Vector2 ScreenSize = new Vector2(70f, 26f);
        private static readonly Vector3 ScreenPosition = new Vector3(0f, 1.4f, 2.2f);

        private readonly MultiplayerSession _session;
        private readonly ILevelPause _pause;
        private readonly SiraLog _log;
        private FloatingScreen? _screen;

        public MultiplayerPauseMenu(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILevelPause pause, SiraLog log) : base(state)
        {
            _session = session;
            _pause = pause;
            _log = log;
        }

        protected override void OnModuleEnabled()
        {
            if (_session.Round == null)
            {
                return;   // normal solo level: vanilla pause
            }

            _pause.ReplaceVanillaPause = true;
            _pause.PauseRequested += Show;
        }

        protected override void OnModuleDisabled()
        {
            _pause.ReplaceVanillaPause = false;
            _pause.PauseRequested -= Show;
            if (_screen != null)
            {
                Object.Destroy(_screen.gameObject);
                _screen = null;
            }
        }

        private void Show()
        {
            if (_screen == null)
            {
                _screen = FloatingScreen.CreateFloatingScreen(ScreenSize, false, ScreenPosition, Quaternion.identity);
                _screen.name = "XC.Multiplayer.PauseMenu";
                BSMLParser.Instance.Parse(Layout, _screen.gameObject, this);
            }

            _screen.gameObject.SetActive(true);
            _log.Info("Multiplayer pause menu shown (the song keeps running).");
        }

        [UIAction("continue")]
        private void Continue()
        {
            _screen?.gameObject.SetActive(false);
            _log.Info("Multiplayer pause menu closed.");
        }

        [UIAction("menu")]
        private void Menu()
        {
            _screen?.gameObject.SetActive(false);
            _log.Info("Leaving the multiplayer level from the pause menu.");
            _pause.ReturnToMenu();
        }
    }
}
