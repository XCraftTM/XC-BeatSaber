#nullable enable
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.FloatingScreen;
using SiraUtil.Logging;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using System.Linq;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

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
            "<vertical active='~can-switch' spacing='0.5' child-control-height='true' child-expand-height='false'>" +
            "<text text='Switch difficulty (you rejoin at the current position)' font-size='3' align='Center' color='#BBBBBB' />" +
            "<text-segments id='difficulties' contents='difficulty-names' select-cell='switch-difficulty' />" +
            "</vertical>" +
            "<horizontal spacing='3' child-expand-width='false' child-align='MiddleCenter'>" +
            "<button text='Menu' on-click='menu' pref-width='26' pref-height='9' hover-hint='Leave the song (you can join again from the lobby)' />" +
            "<action-button text='Continue' on-click='continue' pref-width='26' pref-height='9' />" +
            "</horizontal></vertical>";

        private static readonly Vector2 ScreenSize = new Vector2(80f, 36f);
        private static readonly Vector3 ScreenPosition = new Vector3(0f, 1.4f, 2.2f);

        private readonly MultiplayerSession _session;
        private readonly ILevelPause _pause;
        private readonly ILevelInfoSource _levels;
        private System.Collections.Generic.List<Difficulty> _difficulties = new System.Collections.Generic.List<Difficulty>();
        private readonly SiraLog _log;
        private FloatingScreen? _screen;

        [UIComponent("difficulties")]
        private HMUI.TextSegmentedControl? _difficultySegments = null;

        public MultiplayerPauseMenu(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILevelPause pause, ILevelInfoSource levels, SiraLog log)
            : base(state)
        {
            _session = session;
            _pause = pause;
            _levels = levels;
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

        /// <summary>Per-player difficulty: the other difficulties of the level (not while spectating).</summary>
        [UIValue("can-switch")]
        private bool CanSwitch => _session.Room?.Settings.PerPlayerDifficulty == true && _session.Round?.IsSpectating == false && _difficulties.Count > 1;

        [UIValue("difficulty-names")]
        private System.Collections.Generic.List<object> DifficultyNames => _difficulties.Select(d => (object)UI.SongCard.DifficultyName(d)).ToList();

        [UIAction("switch-difficulty")]
        private void SwitchDifficulty(HMUI.SegmentedControl control, int index)
        {
            RoomModel? room = _session.Room;
            Difficulty current = room?.SelectionFor(room.LocalPlayerId)?.Level.Difficulty ?? Difficulty.Normal;
            if (index < 0 || index >= _difficulties.Count || _difficulties[index] == current)
            {
                return;
            }

            _screen?.gameObject.SetActive(false);
            _session.SwitchDifficulty(_difficulties[index]);
            _pause.ReturnToMenu();
        }

        private void Show()
        {
            if (_screen == null)
            {
                LevelSelection? selection = _session.Round?.Selection;
                _difficulties = selection == null ? new System.Collections.Generic.List<Difficulty>()
                    : _levels.Difficulties(selection.Level.LevelId, selection.Level.Characteristic).ToList();
                _screen = FloatingScreen.CreateFloatingScreen(ScreenSize, false, ScreenPosition, Quaternion.identity);
                _screen.name = "XC.Multiplayer.PauseMenu";
                BSMLParser.Instance.Parse(Layout, _screen.gameObject, this);
                RoomModel? room = _session.Room;
                Difficulty current = room?.SelectionFor(room.LocalPlayerId, _session.Round?.Selection)?.Level.Difficulty ?? Difficulty.Normal;
                _difficultySegments?.SelectCellWithNumber(System.Math.Max(0, _difficulties.IndexOf(current)));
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
