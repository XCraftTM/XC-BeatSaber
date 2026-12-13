#nullable enable
using System.ComponentModel;
using System.Linq;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Parser;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Host-only modal shown when clicking a remote player row (or kick icon) in the lobby player list.
    /// Shows player details (name, ready badge, ping, map status, suggested song) and actions to
    /// transfer host, kick, or ban the player.
    /// </summary>
    internal sealed class PlayerInfoModal : INotifyPropertyChanged
    {
        private static readonly string[] BoundProperties =
        {
            nameof(PlayerHeader),
            nameof(StatusLine),
            nameof(SuggestionLine),
        };

        private readonly MultiplayerSession _session;
        private GameObject? _root;
        private Transform? _modalOriginalParent;
        private BSMLParserParams? _parserParams;
        private int _playerId;
        private string? _pendingAction;
        private float _openedAt;

        [UIValue("show-actions")]
        public bool ShowActions => _pendingAction == null;

        [UIValue("confirming")]
        public bool Confirming => !ShowActions;

        [UIValue("confirm-label")]
        public string ConfirmLabel => $"Confirm {_pendingAction}";

        private void SetAction(string? action)
        {
            _pendingAction = action;
            _openedAt = Time.unscaledTime;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ConfirmLabel)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Confirming)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowActions)));
        }

        [UIComponent("modal")]
        private ModalView? _modal = null;

        [UIComponent("ban-button")]
        private Button? _banButton = null;

        public PlayerInfoModal(MultiplayerSession session)
        {
            _session = session;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>True while the modal is currently displayed.</summary>
        public bool IsShown => _modal != null && _modal.isShown;

        [UIValue("player-header")]
        public string PlayerHeader { get; private set; } = string.Empty;

        [UIValue("status-line")]
        public string StatusLine { get; private set; } = string.Empty;

        [UIValue("suggestion-line")]
        public string SuggestionLine { get; private set; } = string.Empty;

        /// <summary>Mounts the modal once under <paramref name="hostView"/> so BSML inherits its screen and raycaster.</summary>
        public void AttachTo(RectTransform hostView)
        {
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("XcPlayerInfoModal", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(hostView, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = Vector2.zero;
            _root.AddComponent<LayoutElement>().ignoreLayout = true;

            _parserParams = BSMLParser.Instance.Parse(
                Utilities.GetResourceContent(typeof(PlayerInfoModal).Assembly, "XC.Multiplayer.UI.PlayerInfoModalView.bsml"),
                _root,
                this);

            if (_modal != null)
            {
                _modalOriginalParent = _modal.transform.parent;
                _modal.blockerClickedEvent += OnBlockerClicked;
            }

            StyleBanButton();
        }

        /// <summary>Opens the modal for remote player <paramref name="playerId"/> if the local player is host.</summary>
        public void Show(int playerId)
        {
            RoomModel? room = _session.Room;
            if (_parserParams == null || _modal == null || room == null || !room.IsHost || playerId == room.LocalPlayerId)
            {
                return;
            }

            if (FindPlayer(room, playerId) == null)
            {
                return;
            }

            SetAction(null);
            _playerId = playerId;
            UpdateFields(room);
            if (!_modal.isShown)
            {
                _parserParams.EmitEvent("show-modal");
            }
        }

        /// <summary>Updates displayed player info while open; hides if the player left or local player lost host.</summary>
        public void Refresh()
        {
            if (!IsShown)
            {
                return;
            }

            RoomModel? room = _session.Room;
            if (room == null || !room.IsHost || FindPlayer(room, _playerId) == null)
            {
                Hide();
                return;
            }

            UpdateFields(room);
        }

        /// <summary>Closes the modal cleanly if open.</summary>
        public void Hide(bool immediate = false)
        {
            _playerId = 0;
            if (_modal == null)
            {
                return;
            }

            if (immediate)
            {
                if (_modal.isShown)
                {
                    _modal.Hide(false);
                }

                if (_modalOriginalParent != null && _modal.transform.parent != _modalOriginalParent)
                {
                    _modal.transform.SetParent(_modalOriginalParent, true);
                }

                return;
            }

            if (_modal.isShown && _parserParams != null)
            {
                _parserParams.EmitEvent("hide-modal");
            }
        }

        private void OnBlockerClicked()
        {
            _playerId = 0;
        }

        private void UpdateFields(RoomModel room)
        {
            RoomPlayer? player = FindPlayer(room, _playerId);
            if (player == null)
            {
                return;
            }

            var name = new System.Globalization.StringInfo(player.Info.Name);
            string safeName = TextSanitizer.EscapeRichText(name.LengthInTextElements > 22
                ? name.SubstringByTextElements(0, 21) + "…" : player.Info.Name);
            string badge = room.Phase switch
            {
                _ when _playerId == room.HostPlayerId => "<color=#00E5FF>Host</color>",
                RoomPhase.Playing when room.CurrentParticipants.Contains(_playerId) => "<color=#55CCFF>Playing</color>",
                RoomPhase.Loading when room.CurrentParticipants.Contains(_playerId) => "<color=#FFD54F>Loading</color>",
                _ when player.IsReady => "<color=#7CFC8A>Ready</color>",
                _ => "<color=#FFD54F>Not Ready</color>",
            };
            PlayerHeader = $"{safeName}  <size=75%>[{badge}]</size>";

            string pingText = room.RoundTripsMs.TryGetValue(_playerId, out int pingMs)
                ? $"<color=#{PingColor(pingMs)}>{pingMs} ms</color>"
                : "<color=#AAAAAA>– ms</color>";
            string mapText = FormatMapStatus(room, player);
            StatusLine = $"Ping: {pingText}   ·   Map: {mapText}";

            SuggestionLine = FormatSuggestion(room, _playerId);
            foreach (string property in BoundProperties)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
            }
        }

        private static string FormatMapStatus(RoomModel room, RoomPlayer player)
        {
            int id = player.Info.PlayerId;
            if (room.ViolatesRules(id))
            {
                return "<color=#FF5A5A>Forbidden mods</color>";
            }

            if (room.Selection == null)
            {
                return "<color=#AAAAAA>No song selected</color>";
            }

            return player.MapAvailability switch
            {
                MapAvailability.Ready => "<color=#7CFC8A>Ready</color>",
                MapAvailability.Downloading => $"<color=#00E5FF>Downloading {(room.DownloadPercent.TryGetValue(id, out int pct) ? pct : 0)}%</color>",
                MapAvailability.NeedsDownload => "<color=#FFD54F>Needs DL</color>",
                MapAvailability.MissingMods => "<color=#FF5A5A>Missing mods</color>",
                MapAvailability.Unavailable => "<color=#FF9800>No map</color>",
                _ => "<color=#AAAAAA>Checking…</color>",
            };
        }

        private static string FormatSuggestion(RoomModel room, int playerId)
        {
            if (room.Suggestions.TryGetValue(playerId, out Suggestion? suggestion) && suggestion.Level != null)
            {
                string songName = TextSanitizer.EscapeRichText(
                    string.IsNullOrWhiteSpace(suggestion.Level.SongName) ? suggestion.Level.Level.LevelId : suggestion.Level.SongName);
                string diff = SongCard.DifficultyName(suggestion.Level.Level.Difficulty);
                return $"Suggested: <b>{songName}</b>  <color=#00E5FF>({diff})</color>";
            }

            return "<color=#999999>No beatmap suggested</color>";
        }

        private static string PingColor(int roundTripMs) => roundTripMs < 60 ? "7CFC8A" : roundTripMs < 120 ? "FFD54F" : "FF6B6B";

        private static RoomPlayer? FindPlayer(RoomModel room, int playerId)
        {
            for (int i = 0; i < room.Players.Count; i++)
            {
                if (room.Players[i].Info.PlayerId == playerId)
                {
                    return room.Players[i];
                }
            }

            return null;
        }

        private void StyleBanButton()
        {
            if (_banButton == null)
            {
                return;
            }

            Transform? border = _banButton.transform.Find("Border") ?? _banButton.transform.Find("Underline");
            if (border != null && border.TryGetComponent(out ImageView borderImage))
            {
                borderImage.color = new Color(1f, 0.35f, 0.35f, 0.9f);
            }
        }

        [UIAction("make-host")]
        private void MakeHost() => Request("transfer");

        [UIAction("kick")]
        private void Kick() => Request("kick");

        [UIAction("ban")]
        private void Ban() => Request("ban");

        private void Request(string action)
        {
            if (IsShown && ShowActions && Time.unscaledTime - _openedAt >= 0.3f)
            {
                SetAction(action);
            }
        }

        [UIAction("confirm-action")]
        private void Confirm()
        {
            if (!IsShown || _pendingAction == null || Time.unscaledTime - _openedAt < 0.3f
                || _session.Room is not { IsHost: true } room || _playerId == 0
                || room.LocalPlayerId == _playerId || FindPlayer(room, _playerId) == null)
            {
                return;
            }

            int target = _playerId;
            string action = _pendingAction;
            Hide();
            switch (action)
            {
                case "kick": _session.Kick(target); break;
                case "ban": _session.Ban(target); break;
                case "transfer": _session.TransferHost(target); break;
            }
        }

        [UIAction("close")]
        private void Close() => Hide();
    }
}
