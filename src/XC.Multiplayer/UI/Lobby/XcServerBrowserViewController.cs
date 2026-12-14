#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SiraUtil.Logging;
using TMPro;
using UnityEngine;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;
using Zenject;

namespace XC.Multiplayer.UI.Lobby
{
    /// <summary>
    /// Native XC.UI Server Browser listing public XC rooms from <c>GET /rooms</c> in a
    /// structured <see cref="XcTable"/> with auto-refresh and one-click Join / Create Server.
    /// </summary>
    internal sealed class XcServerBrowserViewController : XcViewController
    {
        private const float PageWidth = 112f;
        private const float RefreshIntervalSec = 5f;

        private MultiplayerSession _session = null!;
        private SiraLog _log = null!;

        private XcBadge? _countBadge;
        private XcText? _statusText;
        private XcButton? _refreshBtn;
        private XcTable? _table;

        private bool _loading;
        private float _nextRefreshTime;
        private string _shownSignature = string.Empty;

        /// <summary>Raised when the user clicks Join on a room (passing its room code).</summary>
        public event Action<string>? JoinRoomRequested;

        /// <summary>Raised when the user clicks Create Server.</summary>
        public event Action? CreateRoomRequested;

        [Inject]
        public void Construct(MultiplayerSession session, SiraLog log)
        {
            _session = session;
            _log = log;
        }

        /// <summary>Triggers an immediate reload of the public room list.</summary>
        public void ReloadNow()
        {
            _shownSignature = string.Empty;
            Reload(forceEmptyMessage: true);
        }

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Spacing(2.0f).Padding(0, 0, 1, 0);

            // 1. HEADER BAR
            var headerCard = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "BrowserHeaderCard")
                .Padding(3, 2)
                .Spacing(0f)
                .FitVertical();
            headerCard.Width(PageWidth);

            var headerRow = new XcHStack()
                .Spacing(2.0f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            headerRow.ExpandWidth();

            var titleIcon = new XcIcon(XcIconId.Search, 4.4f).Color(p => p.AccentSecondary);
            var titleCol = new XcVStack()
                .Spacing(0.2f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: true, height: false);
            titleCol.ExpandWidth();

            var titleLine = new XcHStack()
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            titleLine.ExpandWidth();
            titleLine.Add(
                new XcText("Server Browser", XcTextStyle.Subtitle).Bold().Wrap(false),
                _countBadge = new XcBadge("0 ROOMS", XcBadgeVariant.Neutral));

            _statusText = new XcText("Loading public rooms...", XcTextStyle.Caption)
                .Wrap(false)
                .Color(p => p.TextSecondary);
            _statusText.ExpandWidth();
            titleCol.Add(titleLine, _statusText);

            _refreshBtn = new XcButton("Refresh", XcButtonVariant.Secondary, XcButtonSize.Sm)
                .OnClick(() => Reload(forceEmptyMessage: false));
            _refreshBtn.Width(19f);

            var createBtn = new XcButton("Create Server", XcButtonVariant.Primary, XcButtonSize.Sm, XcIconId.Plus)
                .OnClick(() => CreateRoomRequested?.Invoke());
            createBtn.Width(28f);

            headerRow.Add(titleIcon, titleCol, _refreshBtn, createBtn);
            headerCard.Add(headerRow);

            // 2. ROOMS TABLE
            var columns = new[]
            {
                new XcTableColumn("ROOM", flex: 2.4f, alignment: TextAlignmentOptions.MidlineLeft),
                new XcTableColumn("MODE", width: 20f, alignment: TextAlignmentOptions.MidlineLeft),
                new XcTableColumn("PLAYERS", width: 14f, alignment: TextAlignmentOptions.Midline),
                new XcTableColumn("STATUS", width: 16f, alignment: TextAlignmentOptions.Midline),
                new XcTableColumn("ACTION", width: 16f, alignment: TextAlignmentOptions.Midline),
            };

            _table = new XcTable(
                columns,
                bodyHeight: 46f,
                rowHeight: 7.4f,
                emptyMessage: "Loading public rooms...");
            _table.Width(PageWidth);

            root.Add(headerCard, _table);
        }

        /// <inheritdoc />
        protected override void OnActivated(bool firstActivation)
        {
            _nextRefreshTime = Time.unscaledTime + RefreshIntervalSec;
            ReloadNow();
        }

        private void Update()
        {
            if (!isActivated || _loading)
            {
                return;
            }

            if (Time.unscaledTime >= _nextRefreshTime)
            {
                _nextRefreshTime = Time.unscaledTime + RefreshIntervalSec;
                Reload(forceEmptyMessage: false);
            }
        }

        private async void Reload(bool forceEmptyMessage)
        {
            if (_loading || _table == null)
            {
                return;
            }

            _loading = true;
            _nextRefreshTime = Time.unscaledTime + RefreshIntervalSec;
            _refreshBtn?.Interactable(false);
            if (forceEmptyMessage && _table.RowCount == 0)
            {
                _table.SetEmptyMessage("Loading public rooms...");
            }

            if (_statusText != null)
            {
                _statusText.Text = $"Querying {_session.Config.ServerUrl}...";
            }

            try
            {
                List<PublicRoom> rooms = await _session.GetPublicRoomsAsync();
                if (!isActivated || _table == null)
                {
                    return;
                }

                ApplyRooms(rooms);
                _log.Debug($"XC Server Browser: {rooms.Count} public room(s).");
            }
            catch (Exception ex)
            {
                if (isActivated && _table != null)
                {
                    _shownSignature = string.Empty;
                    _table.ClearRows();
                    _table.SetEmptyMessage($"Could not load public rooms: {ex.Message}");
                    _countBadge?.Set("OFFLINE", XcBadgeVariant.Danger);
                    if (_statusText != null)
                    {
                        _statusText.Text = "Connection failed - press Refresh to try again.";
                    }
                }
            }
            finally
            {
                _loading = false;
                _refreshBtn?.Interactable(true);
            }
        }

        private void ApplyRooms(List<PublicRoom> rooms)
        {
            if (_table == null)
            {
                return;
            }

            _countBadge?.Set(
                rooms.Count == 1 ? "1 ROOM" : $"{rooms.Count} ROOMS",
                rooms.Count > 0 ? XcBadgeVariant.Success : XcBadgeVariant.Neutral);
            if (_statusText != null)
            {
                _statusText.Text = rooms.Count > 0
                    ? "Auto-refreshes every 5s - click Join to enter a lobby."
                    : "No open public rooms right now - create one or try Quick Play.";
            }

            string signature = string.Join(";", rooms.Select(r =>
                $"{r.Code}|{r.Name}|{r.Phase}|{r.PlayerCount}/{r.MaxPlayers}|{r.IsQuickPlay}|{(int)r.Difficulties}|{r.SongName}"));
            if (signature == _shownSignature && (rooms.Count > 0 || _table.RowCount == 0))
            {
                if (rooms.Count == 0)
                {
                    _table.SetEmptyMessage("No public rooms right now.\nClick Create Server or try Quick Play.");
                }

                return;
            }

            _shownSignature = signature;
            _table.ClearRows();
            if (rooms.Count == 0)
            {
                _table.SetEmptyMessage("No public rooms right now.\nClick Create Server or try Quick Play.");
                return;
            }

            foreach (PublicRoom room in rooms)
            {
                string code = room.Code;
                bool full = room.PlayerCount >= room.MaxPlayers;

                // Col 0: Room Name + song/code caption
                var roomCol = new XcVStack()
                    .Spacing(0.1f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: true, height: false);
                var nameText = new XcText(string.IsNullOrWhiteSpace(room.Name) ? $"Room {code}" : room.Name, XcTextStyle.Label)
                    .Bold()
                    .Wrap(false);
                nameText.ExpandWidth();
                string sub = string.IsNullOrWhiteSpace(room.SongName)
                    ? $"Code: {code}"
                    : $"{room.SongName} - {code}";
                var subText = new XcText(sub, XcTextStyle.Caption)
                    .Wrap(false)
                    .Color(p => p.TextSecondary);
                subText.ExpandWidth();
                roomCol.Add(nameText, subText);

                // Col 1: Mode + Difficulty
                string modeLabel = room.IsQuickPlay
                    ? $"Quick - {FormatDifficulty(room.Difficulties)}"
                    : "Custom";

                // Col 2: Players
                string playersLabel = $"{room.PlayerCount} / {room.MaxPlayers}";

                // Col 3: Phase badge
                XcBadgeVariant badgeVariant = full
                    ? XcBadgeVariant.Warning
                    : string.Equals(room.Phase, "Lobby", StringComparison.OrdinalIgnoreCase)
                        ? XcBadgeVariant.Success
                        : XcBadgeVariant.Accent;
                string phaseLabel = full ? "FULL" : (room.Phase ?? "Lobby").ToUpperInvariant();
                var phaseBadge = new XcBadge(phaseLabel, badgeVariant);

                // Col 4: Join button
                var joinBtn = new XcButton(full ? "Full" : "Join", full ? XcButtonVariant.Ghost : XcButtonVariant.Primary, XcButtonSize.Sm)
                    .Interactable(!full)
                    .OnClick(() => JoinRoomRequested?.Invoke(code));
                joinBtn.Width(14.5f);

                _table.AddRow(
                    new object[] { roomCol, modeLabel, playersLabel, phaseBadge, joinBtn },
                    onClick: full ? null : () => JoinRoomRequested?.Invoke(code));
            }
        }

        private static string FormatDifficulty(DifficultyMask mask) => mask switch
        {
            DifficultyMask.Easy => "Easy",
            DifficultyMask.Normal => "Normal",
            DifficultyMask.Hard => "Hard",
            DifficultyMask.Expert => "Expert",
            DifficultyMask.ExpertPlus => "Expert+",
            _ => "All",
        };
    }
}
