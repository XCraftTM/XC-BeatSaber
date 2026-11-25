#nullable enable
using System;
using System.ComponentModel;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using UnityEngine;
using UnityEngine.UI;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// XC controls in the middle of the lobby, below the vanilla Start button: start status
    /// (downloads, countdown, whose turn it is) and, during a running round, jump in (#6) or
    /// watch (#3). Room options live in the "Multiplayer" tab (<see cref="RoomOptionsTab"/>),
    /// code and public/private also in the title bar (<see cref="TitleIcons"/>).
    /// </summary>
    /// <remarks>
    /// Not a view controller: it is parsed into the vanilla lobby view, so it stays on the
    /// same screen plane (the bottom screen lies on the floor in VR).
    /// </remarks>
    internal sealed class LobbyControlsPanel : INotifyPropertyChanged, ITickable
    {
        private const float StatusRefreshSec = 0.5f;
        private const float GapBelowStartUnits = 2f;
        private const float PanelWidthUnits = 110f;
        private const float PanelHeightUnits = 30f;

        private static readonly string[] BoundProperties = { nameof(StatusText), nameof(HasStatus), nameof(CanJoinRound) };

        private readonly MultiplayerSession _session;
        private GameObject? _root;
        private RectTransform? _placeBelow;
        private float _nextStatusRefresh;

        public LobbyControlsPanel(MultiplayerSession session) => _session = session;

        public event PropertyChangedEventHandler? PropertyChanged;

        [UIValue("status-text")]
        public string StatusText
        {
            get
            {
                RoomModel? room = _session.Room;
                if (room == null)
                {
                    return string.Empty;
                }

                long secondsLeft = Math.Max(0, (room.CountdownEndServerMs - _session.ServerTimeMs + 999) / 1000);
                return room.StartStage switch
                {
                    StartStage.WaitingForMaps => $"<color=#FFD54F>Waiting for downloads ({secondsLeft} s)</color>",
                    StartStage.Countdown => $"<color=#FFD54F>Starting in {secondsLeft} s</color>",
                    _ when room.IsQuickPlay && room.Phase == RoomPhase.Lobby => "Suggest a level and press Ready",
                    _ when room.Phase == RoomPhase.Lobby && room.PickerPlayerId == room.LocalPlayerId && !room.IsHost => "<color=#00E5FF>Your turn: pick the song</color>",
                    _ when room.Phase == RoomPhase.Lobby && room.PickerPlayerId != room.HostPlayerId && room.PickerPlayerId != 0 => $"{room.NameOf(room.PickerPlayerId)} picks the song",
                    _ when room.Phase == RoomPhase.Lobby && room.Settings.SongSelection == SongPickMode.Vote => "Vote: suggest a song, the most wanted one is played",
                    _ => string.Empty,
                };
            }
        }

        [UIValue("has-status")]
        public bool HasStatus => StatusText.Length > 0;

        [UIValue("can-join-round")]
        public bool CanJoinRound => _session.Room?.Phase == RoomPhase.Playing && _session.Round == null;

        /// <summary>Short room status for the title bar ("Public", "Private", "Quick Play").</summary>
        public string RoomStatus => _session.Room switch
        {
            null => string.Empty,
            RoomModel { IsQuickPlay: true } => "Quick Play",
            RoomModel room => room.Settings.IsPublic ? "Public" : "Private",
        };

        /// <summary>Builds the panel inside <paramref name="lobbyView"/> once, below <paramref name="placeBelow"/>.</summary>
        public void AttachTo(RectTransform lobbyView, RectTransform placeBelow)
        {
            _placeBelow = placeBelow;
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("XcLobbyControls", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(lobbyView, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(PanelWidthUnits, PanelHeightUnits);
            _root.AddComponent<LayoutElement>().ignoreLayout = true;   // vanilla layout groups must not move it

            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(LobbyControlsPanel).Assembly, "XC.Multiplayer.UI.LobbyControlsView.bsml"), _root, this);
        }

        /// <summary>Shows or hides the panel (only visible while the XC lobby is shown).</summary>
        public void SetVisible(bool visible)
        {
            if (_root == null)
            {
                return;
            }

            _root.SetActive(visible);
            if (visible)
            {
                Place();
            }
        }

        /// <summary>
        /// Below the Start/Ready button. The vanilla layout settles only after the view is
        /// shown (and the button hides during countdowns), so this runs again while visible;
        /// the last good position is kept while the button is hidden.
        /// </summary>
        private void Place()
        {
            if (_root == null || _placeBelow == null || !_placeBelow.gameObject.activeInHierarchy || _placeBelow.rect.height <= 0f)
            {
                return;
            }

            var rect = (RectTransform)_root.transform;
            var parent = (RectTransform)rect.parent;
            Vector3 bottom = parent.InverseTransformPoint(_placeBelow.TransformPoint(new Vector3(_placeBelow.rect.center.x, _placeBelow.rect.yMin, 0f)));
            rect.localPosition = new Vector3(0f, bottom.y - GapBelowStartUnits, 0f);
        }

        /// <summary>Re-reads all bound values (call on room changes).</summary>
        public void Refresh()
        {
            foreach (string property in BoundProperties)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
            }
        }

        public void Tick()
        {
            // The countdown changes without room events.
            if (_root != null && _root.activeInHierarchy && Time.unscaledTime >= _nextStatusRefresh)
            {
                _nextStatusRefresh = Time.unscaledTime + StatusRefreshSec;
                Place();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasStatus)));
            }
        }

        [UIAction("join-round")]
        private void JoinRound() => _session.JoinRound();

        [UIAction("spectate")]
        private void Spectate() => _session.Spectate();
    }
}
