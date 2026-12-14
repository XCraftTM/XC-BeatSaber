#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using IPA.Loader;
using TMPro;
using UnityEngine;
using UnityEngine.XR;
using XC.Core.Api;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Overlays;
using XC.UI.Theme;
using Zenject;

namespace XC.Multiplayer.UI.Lobby
{
    /// <summary>
    /// Real Right Screen of the redesigned BSML-free XC Multiplayer Lobby:
    /// full-size 3-column <see cref="XcTable"/> Player List &amp; Last Results switcher:
    /// - Color-coded leading status icon (Host / Ready / Downloading / Spectating / Missing / Not Ready)
    /// - Platform icon (Steam / Meta / Gamepad) + bold player name + compact ping/status subtitle
    /// - Extra-wide Suggested Map column showing full song titles without clipping
    /// - Recolored native Beat Saber Modifier icons with Hover-Tooltips
    /// - Click any player row for Pick Map, local XC Voice volume/mute, and Host Moderation (Make Host / Kick / Ban).
    /// </summary>
    internal sealed class XcLobbyRightViewController : XcViewController
    {
        private enum PlayerStatusKind
        {
            Host,
            Ready,
            NotReady,
            Downloading,
            Spectating,
            Issue,
        }

        private MultiplayerSession _session = null!;
        private IXcVoiceControl? _voice;

        private bool _built;
        private int _activeTab;
        private string _lastRosterSignature = string.Empty;
        private ResultsPacket? _lastRenderedResults;

        private XcText? _playerCountText;
        private XcSegmentedTabs? _modeTabs;
        private XcTable? _rosterTable;
        private XcTable? _resultsTable;

        [Inject]
        public void Construct(MultiplayerSession session, [InjectOptional] IXcVoiceControl? voice = null)
        {
            _session = session;
            _voice = voice;
        }

        /// <summary>Raised when a player clicks "Pick Map" inside another player's info modal.</summary>
        public event Action<LevelSelection>? PickSuggestedLevelRequested;

        /// <summary>Resets tab selection and cached signatures when entering a new room.</summary>
        public void ResetForRoom()
        {
            _activeTab = 0;
            _lastRosterSignature = string.Empty;
            _lastRenderedResults = null;
            if (_built)
            {
                _modeTabs?.Select(0, notify: false);
                ApplyTabVisibility();
                Refresh();
            }
        }

        /// <summary>Refreshes the Players and Last Results tables from <see cref="MultiplayerSession.Room"/>.</summary>
        public void Refresh()
        {
            if (!_built)
            {
                return;
            }

            RoomModel? room = _session.Room;
            if (room == null)
            {
                return;
            }

            if (_playerCountText != null)
            {
                _playerCountText.Text = $"{room.PlayerCount} / {room.Settings.MaxPlayers}";
            }

            string rosterSig = ComputeRosterSignature(room);
            if (!string.Equals(rosterSig, _lastRosterSignature, StringComparison.Ordinal))
            {
                _lastRosterSignature = rosterSig;
                RebuildRosterTable(room);
            }

            if (!ReferenceEquals(room.LastResults, _lastRenderedResults))
            {
                _lastRenderedResults = room.LastResults;
                RebuildResultsTable(room);
            }
        }

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            float contentWidth = Mathf.Min(SafeContentWidth, 96f);
            root.Spacing(1.4f).Padding(0, 0, 1, 0);

            var header = new XcHStack(name: "MpRightHeader")
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft);
            header.Size(contentWidth, 6.2f);
            header.Layout.minHeight = 6.2f;
            header.Layout.flexibleHeight = 0f;

            _playerCountText = new XcText("1 / 12", XcTextStyle.Caption).Color(p => p.TextMuted);

            _modeTabs = new XcSegmentedTabs(new[] { "Players", "Last Results" }, _activeTab, XcTabVariant.Pill)
                .OnSelect(idx =>
                {
                    _activeTab = idx;
                    ApplyTabVisibility();
                });
            _modeTabs.Size(38f, 5.6f);

            header.Add(
                new XcIcon(XcIconId.Crown, 4.0f).Color(p => p.AccentSecondary),
                new XcText("Lobby Players", XcTextStyle.Subtitle).Bold(),
                _playerCountText,
                new XcSpacer(),
                _modeTabs);

            _rosterTable = new XcTable(
                new[]
                {
                    new XcTableColumn("Player", flex: 2.0f, alignment: TextAlignmentOptions.MidlineLeft),
                    new XcTableColumn("Suggested Map", flex: 3.5f, alignment: TextAlignmentOptions.MidlineLeft),
                    new XcTableColumn("Mods", width: 12.5f, alignment: TextAlignmentOptions.Midline),
                },
                bodyHeight: 54f,
                rowHeight: 9.0f,
                emptyMessage: "No players in lobby.");
            _rosterTable.Width(contentWidth);

            _resultsTable = new XcTable(
                new[]
                {
                    new XcTableColumn("#", width: 6f, alignment: TextAlignmentOptions.Midline),
                    new XcTableColumn("Player", flex: 2.5f, alignment: TextAlignmentOptions.MidlineLeft),
                    new XcTableColumn("Score", width: 15.5f, alignment: TextAlignmentOptions.MidlineRight),
                    new XcTableColumn("Acc", width: 12.5f, alignment: TextAlignmentOptions.MidlineRight),
                    new XcTableColumn("Combo", width: 10.5f, alignment: TextAlignmentOptions.MidlineRight),
                    new XcTableColumn("Miss", width: 8.5f, alignment: TextAlignmentOptions.MidlineRight),
                },
                bodyHeight: 54f,
                rowHeight: 6.8f,
                emptyMessage: "No round results yet.");
            _resultsTable.Width(contentWidth);

            var footer = new XcText("Click player for map pick, voice volume & moderation", XcTextStyle.Caption)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.TextMuted);
            footer.Width(contentWidth);

            root.Add(header, _rosterTable, _resultsTable, footer);

            _built = true;
            ApplyTabVisibility();
            Refresh();
        }

        private void ApplyTabVisibility()
        {
            _rosterTable?.Visible(_activeTab == 0);
            _resultsTable?.Visible(_activeTab == 1);
            RebuildAllLayouts();
        }

        private void RebuildRosterTable(RoomModel room)
        {
            if (_rosterTable == null)
            {
                return;
            }

            _rosterTable.ClearRows();
            bool localGamepad = IsLocalGamepadActive();

            foreach (RoomPlayer player in room.Players)
            {
                int playerId = player.Info.PlayerId;
                bool isLocal = playerId == room.LocalPlayerId;
                bool isHost = playerId == room.HostPlayerId;
                bool violates = room.ViolatesRules(playerId);
                int dlPct = room.DownloadPercent.TryGetValue(playerId, out int pct) ? pct : 0;
                int pingMs = room.RoundTripsMs.TryGetValue(playerId, out int rtt) ? rtt : 0;

                (PlayerStatusKind status, string statusNote, string statusTooltip) = ClassifyPlayerStatus(room, player, isHost, violates, dlPct);
                (XcIconId platIcon, string platName) = ResolvePlatform(player.Info.Platform, isLocal && localGamepad);

                // Suggested or active map for Column 2
                LevelSelection? playerSuggestion = room.Suggestions.TryGetValue(playerId, out Suggestion? sug) ? sug.Level : null;
                LevelSelection? shownMap = playerSuggestion ?? (isHost ? room.Selection : null);

                string songTitle = shownMap != null && !string.IsNullOrEmpty(shownMap.SongName) ? shownMap.SongName : "—";
                string mapSubLine = BuildMapSubtitle(room, playerId, shownMap, status);

                // Active or suggested modifiers for Column 3
                List<XcIconId> modIcons = CollectModifierIcons(room, playerId, sug);

                // Column 1: Status Icon + Platform Icon + Name + tiny ping/status subtitle
                var playerCell = new XcHStack()
                    .Spacing(1.5f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: true);

                var statusIcon = new XcIcon(StatusIconFor(status), 3.3f).Color(StatusColorFor(status));
                statusIcon.Tooltip(statusTooltip);

                var nameStack = new XcVStack()
                    .Spacing(0.0f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: true, height: false);
                nameStack.ExpandWidth();

                var nameRow = new XcHStack()
                    .Spacing(1.0f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: false);
                nameRow.Height(4.8f);
                nameRow.ExpandWidth();

                var platIconEl = new XcIcon(platIcon, 3.0f)
                    .Color(p => platIcon == XcIconId.Meta ? p.AccentSecondary : p.TextSecondary);
                platIconEl.Tooltip(platName);

                var nameText = new XcText(player.Info.Name, XcTextStyle.Body)
                    .Bold()
                    .Wrap(false)
                    .Color(p => p.TextPrimary);
                nameText.ExpandWidth();
                nameRow.Add(platIconEl, nameText);

                string pingPart = pingMs > 0 ? $"{pingMs}ms" : string.Empty;
                string subLine = string.IsNullOrEmpty(statusNote)
                    ? (string.IsNullOrEmpty(pingPart) ? "Connected" : pingPart)
                    : (string.IsNullOrEmpty(pingPart) ? statusNote : $"{statusNote} - {pingPart}");

                var subText = new XcText(subLine, XcTextStyle.Caption)
                    .FontSize(2.45f)
                    .Wrap(false)
                    .Color(p => status == PlayerStatusKind.Downloading || status == PlayerStatusKind.Host
                        ? p.Warning
                        : (status == PlayerStatusKind.Issue ? p.Danger : p.TextMuted));
                subText.ExpandWidth();

                nameStack.Add(nameRow, subText);
                playerCell.Add(statusIcon, nameStack);

                // Column 2: Extra-wide Suggested Map
                var mapCell = new XcVStack()
                    .Spacing(0.0f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: true, height: false);
                var songText = new XcText(songTitle, XcTextStyle.Body)
                    .Wrap(false)
                    .Color(p => songTitle == "—" ? p.TextMuted : p.TextPrimary);
                songText.ExpandWidth();
                var diffText = new XcText(mapSubLine, XcTextStyle.Caption)
                    .FontSize(2.55f)
                    .Wrap(false)
                    .Color(p => p.TextMuted);
                diffText.ExpandWidth();
                mapCell.Add(songText, diffText);

                // Column 3: Recolored native Beat Saber Modifier Icons
                var modsCell = new XcHStack()
                    .Spacing(1.0f)
                    .Align(TextAnchor.MiddleCenter)
                    .ExpandChildren(width: false, height: false);
                if (modIcons.Count == 0)
                {
                    modsCell.Add(new XcText("—", XcTextStyle.Caption).Color(p => p.TextMuted));
                }
                else
                {
                    int shownCount = Math.Min(modIcons.Count, 3);
                    for (int i = 0; i < shownCount; i++)
                    {
                        XcIconId iconId = modIcons[i];
                        var ic = new XcIcon(iconId, 3.3f).Color(p => p.AccentSecondary);
                        ic.Tooltip(ModifierTooltip(iconId));
                        modsCell.Add(ic);
                    }

                    if (modIcons.Count > 3)
                    {
                        var more = new XcText($"+{modIcons.Count - 3}", XcTextStyle.Caption)
                            .FontSize(2.4f)
                            .Bold()
                            .Color(p => p.TextSecondary);
                        more.Tooltip(string.Join(", ", modIcons.Skip(3).Select(ModifierTooltip)));
                        modsCell.Add(more);
                    }
                }

                // Capture values for modal click
                int capturedId = playerId;
                string capturedName = player.Info.Name;
                string capturedPlat = platName;
                XcIconId capturedPlatIcon = platIcon;
                string capturedStatus = string.IsNullOrEmpty(statusNote) ? statusTooltip : statusNote;
                string capturedPing = pingMs > 0 ? $"{pingMs}ms" : "Connected";
                LevelSelection? capturedMap = shownMap;

                _rosterTable.AddRow(
                    new object?[] { playerCell, mapCell, modsCell },
                    onClick: () => OpenPlayerModal(capturedId, capturedName, capturedPlat, capturedPlatIcon, capturedStatus, capturedPing, capturedMap),
                    highlighted: isHost || isLocal);
            }

            RebuildAllLayouts();
        }

        private void RebuildResultsTable(RoomModel room)
        {
            if (_resultsTable == null)
            {
                return;
            }

            _resultsTable.ClearRows();
            ResultsPacket? results = room.LastResults;
            if (results == null || results.Results.Count == 0)
            {
                RebuildAllLayouts();
                return;
            }

            var ordered = results.Results
                .OrderBy(r => r.EndReason == LevelEndReason.Cleared ? 0 : 1)
                .ThenByDescending(r => r.Score)
                .ToList();

            bool localGamepad = IsLocalGamepadActive();
            for (int i = 0; i < ordered.Count; i++)
            {
                PlayerResult r = ordered[i];
                bool isLocal = r.PlayerId == room.LocalPlayerId;
                RoomPlayer? member = room.Players.FirstOrDefault(p => p.Info.PlayerId == r.PlayerId);
                (XcIconId platIcon, _) = ResolvePlatform(member?.Info.Platform ?? Platform.Unknown, isLocal && localGamepad);

                string rankText = r.EndReason == LevelEndReason.Cleared ? $"#{i + 1}" : "—";
                string scoreText = r.Score.ToString("N0", CultureInfo.InvariantCulture);
                string accTextStr = $"{r.AccuracyBasisPoints / 100.0:0.00}%";
                string comboText = r.MaxCombo.ToString("N0", CultureInfo.InvariantCulture);
                string missTextStr = r.EndReason == LevelEndReason.Failed
                    ? "FAIL"
                    : r.EndReason == LevelEndReason.Quit
                        ? "QUIT"
                        : (r.Misses == 0 ? "FC" : r.Misses.ToString(CultureInfo.InvariantCulture));

                var playerCell = new XcHStack()
                    .Spacing(1.2f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: false);
                var pIcon = new XcIcon(platIcon, 3.0f)
                    .Color(p => platIcon == XcIconId.Meta ? p.AccentSecondary : p.TextSecondary);
                var pName = new XcText(r.PlayerName, XcTextStyle.Body).Bold().Wrap(false).Color(p => p.TextPrimary);
                pName.ExpandWidth();
                playerCell.Add(pIcon, pName);

                var accText = new XcText(accTextStr, XcTextStyle.Body)
                    .Bold()
                    .Align(TextAlignmentOptions.MidlineRight)
                    .Wrap(false)
                    .Color(p => i == 0 && r.EndReason == LevelEndReason.Cleared ? p.AccentSecondary : p.TextPrimary);

                var missText = new XcText(missTextStr, XcTextStyle.Body)
                    .Bold()
                    .Align(TextAlignmentOptions.MidlineRight)
                    .Wrap(false)
                    .Color(p => missTextStr == "FC"
                        ? p.Success
                        : (r.EndReason != LevelEndReason.Cleared ? p.Danger : p.TextSecondary));

                string summary = $"{rankText} {r.PlayerName} - {scoreText} ({accTextStr})";
                _resultsTable.AddRow(
                    new object?[] { rankText, playerCell, scoreText, accText, comboText, missText },
                    onClick: () => ShowToast(summary, XcBadgeVariant.Info, 2.0f),
                    highlighted: isLocal || (i == 0 && r.EndReason == LevelEndReason.Cleared));
            }

            RebuildAllLayouts();
        }

        private void OpenPlayerModal(
            int playerId,
            string playerName,
            string platformName,
            XcIconId platformIcon,
            string statusText,
            string pingText,
            LevelSelection? map)
        {
            RoomModel? room = _session.Room;
            if (room == null)
            {
                return;
            }

            bool isLocal = playerId == room.LocalPlayerId;
            float modalWidth = Mathf.Min(SafeContentWidth - 2f, 92f);
            XcModal modal = ShowModal(isLocal ? $"{playerName} (You)" : playerName, width: modalWidth, icon: platformIcon);

            modal.AddBody(
                new XcText($"{platformName}  -  {statusText}  -  {pingText}", XcTextStyle.Body)
                    .Color(p => p.TextSecondary));

            if (room.ViolatesRules(playerId))
            {
                modal.AddBody(
                    new XcText("Warning: player has a blocked mod enabled.", XcTextStyle.Caption)
                        .Bold()
                        .Color(p => p.Danger));
            }

            // Pick / Suggest this player's map
            if (map != null && room.Phase == RoomPhase.Lobby && room.StartStage == StartStage.None)
            {
                string verb = room.CanPick ? "Pick Map" : "Suggest Map";
                var pickBtn = new XcButton($"{verb}: {map.SongName}", XcButtonVariant.Primary, XcButtonSize.Sm, XcIconId.Play)
                    .OnClick(() =>
                    {
                        modal.Close();
                        PickSuggestedLevelRequested?.Invoke(map);
                        ShowToast($"{verb}: {map.SongName}", XcBadgeVariant.Success, 1.6f);
                    });
                pickBtn.ExpandWidth();
                modal.AddBody(pickBtn);
            }

            // Local XC Voice controls (available for remote players whenever XC.Voice is enabled!)
            if (!isLocal && _voice?.IsAvailable == true)
            {
                float initialVolPct = Mathf.Round(_voice.GetUserVolume(playerName) * 100f);
                bool initialMuted = _voice.IsUserMuted(playerName);

                XcToggle? muteToggle = null;
                var volSlider = new XcSlider(0f, 200f, initialVolPct, step: 10f, integerOnly: true, v => $"{v:0}%")
                    .OnChange(v =>
                    {
                        _voice.SetUserVolume(playerName, v / 100f);
                        muteToggle?.SetValue(v <= 0.1f, notify: false);
                    });
                volSlider.Width(54f);
                muteToggle = new XcToggle(initialMuted)
                    .OnChange(muted =>
                    {
                        _voice.SetUserMuted(playerName, muted);
                        volSlider.SetValue(Mathf.Round(_voice.GetUserVolume(playerName) * 100f), notify: false);
                    });

                modal.AddBody(
                    new XcDivider("VOICE CHAT"),
                    new XcSettingRow("Player volume", volSlider),
                    new XcSettingRow("Mute player locally", muteToggle));
            }

            // Host-only moderation actions
            if (room.IsHost && !isLocal)
            {
                var modRow = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
                modRow.Add(
                    new XcButton("Make Host", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Crown)
                        .OnClick(() =>
                        {
                            modal.Close();
                            ShowConfirm(
                                "Transfer Host?",
                                $"Transfer room host rights to {playerName}?",
                                "Make Host",
                                () =>
                                {
                                    _session.TransferHost(playerId);
                                    ShowToast($"Transferred host to {playerName}", XcBadgeVariant.Info, 1.8f);
                                });
                        }),
                    new XcButton("Kick", XcButtonVariant.Secondary, XcButtonSize.Md)
                        .OnClick(() =>
                        {
                            modal.Close();
                            ShowConfirm(
                                "Kick Player?",
                                $"Kick {playerName} from this lobby?",
                                "Kick",
                                () =>
                                {
                                    _session.Kick(playerId);
                                    ShowToast($"Kicked {playerName}", XcBadgeVariant.Warning, 1.6f);
                                },
                                destructive: true);
                        }),
                    new XcButton("Ban", XcButtonVariant.Danger, XcButtonSize.Md, XcIconId.Warning)
                        .OnClick(() =>
                        {
                            modal.Close();
                            ShowConfirm(
                                "Ban Player?",
                                $"Permanently ban {playerName} from this lobby?",
                                "Ban",
                                () =>
                                {
                                    _session.Ban(playerId);
                                    ShowToast($"Banned {playerName}", XcBadgeVariant.Danger, 1.8f);
                                },
                                destructive: true);
                        }));

                modal.AddBody(new XcDivider("HOST MODERATION"), modRow);
            }

            modal.AddFooter(
                new XcSpacer(),
                new XcButton("Close", XcButtonVariant.Secondary, XcButtonSize.Md).OnClick(modal.Close).Width(20f));
        }

        private static string ComputeRosterSignature(RoomModel room)
        {
            var sb = new StringBuilder(256);
            sb.Append((int)room.Phase).Append('|').Append(room.HostPlayerId).Append('|')
              .Append(room.Settings.PerPlayerDifficulty).Append('|').Append(room.Settings.PerPlayerModifiers).Append('|')
              .Append(room.Selection?.Level.LevelId ?? string.Empty).Append('|')
              .Append(room.Selection != null ? (int)room.Selection.Level.Difficulty : -1).Append('|')
              .Append(room.Selection != null ? (uint)room.Selection.Modifiers : 0u).Append('|')
              .Append(room.Selection != null ? (int)room.Selection.SongSpeed : 0).Append(';');

            foreach (RoomPlayer p in room.Players)
            {
                int id = p.Info.PlayerId;
                int dl = room.DownloadPercent.TryGetValue(id, out int pct) ? pct : -1;
                // Bucket ping in 5ms steps to avoid needless row rebuilds every tick while keeping ping fresh.
                int pingBucket = room.RoundTripsMs.TryGetValue(id, out int rtt) ? (rtt / 5) * 5 : 0;
                sb.Append(id).Append(':')
                  .Append(p.Info.Name).Append(':')
                  .Append((int)p.Info.Platform).Append(':')
                  .Append(p.IsReady ? '1' : '0')
                  .Append((int)p.MapAvailability).Append(':')
                  .Append(room.ViolatesRules(id) ? '1' : '0')
                  .Append(dl).Append(':')
                  .Append(pingBucket).Append(':');

                if (room.Suggestions.TryGetValue(id, out Suggestion? s))
                {
                    sb.Append(s.Level?.Level.LevelId ?? string.Empty).Append(',')
                      .Append(s.Level != null ? (int)s.Level.Level.Difficulty : -1).Append(',')
                      .Append(s.HasModifiers ? (uint)s.Modifiers : 0u).Append(',')
                      .Append(s.HasModifiers ? (int)s.SongSpeed : 0);
                }

                if (room.Options.TryGetValue(id, out PlayerOptions? opt))
                {
                    sb.Append('/').Append(opt.HasDifficulty ? (int)opt.Difficulty : -1)
                      .Append('/').Append(opt.HasModifiers ? (uint)opt.Modifiers : 0u);
                }

                sb.Append(';');
            }

            return sb.ToString();
        }

        private (PlayerStatusKind Kind, string Note, string Tooltip) ClassifyPlayerStatus(
            RoomModel room, RoomPlayer player, bool isHost, bool violates, int downloadPercent)
        {
            if (violates)
            {
                return (PlayerStatusKind.Issue, "Blocked Mod", "Has a room-blocked mod enabled");
            }

            if (player.MapAvailability == MapAvailability.MissingMods)
            {
                return (PlayerStatusKind.Issue, "Missing Mods", "Missing required mods (stays in lobby, spectate disabled)");
            }

            if (player.MapAvailability == MapAvailability.Unavailable)
            {
                return (PlayerStatusKind.Issue, "No Map", "Does not have the selected map");
            }

            if (player.MapAvailability == MapAvailability.Downloading)
            {
                string pctNote = downloadPercent > 0 ? $"DL {downloadPercent}%" : "Downloading";
                return (PlayerStatusKind.Downloading, pctNote, "Downloading map via BeatSaver / XC Map Share");
            }

            if (room.Phase == RoomPhase.Playing && !room.CurrentParticipants.Contains(player.Info.PlayerId))
            {
                return (PlayerStatusKind.Spectating, "Lobby / Spec", "Watching or waiting in lobby");
            }

            if (player.Info.PlayerId == room.LocalPlayerId && _session.WantsSpectate)
            {
                return (PlayerStatusKind.Spectating, "Spectate", "Will spectate the round");
            }

            if (isHost)
            {
                return (PlayerStatusKind.Host, "Host", "Room Host");
            }

            if (player.IsReady)
            {
                return (PlayerStatusKind.Ready, string.Empty, "Ready");
            }

            return (PlayerStatusKind.NotReady, string.Empty, "Not Ready");
        }

        private static string BuildMapSubtitle(RoomModel room, int playerId, LevelSelection? map, PlayerStatusKind status)
        {
            if (status == PlayerStatusKind.Spectating && map == null)
            {
                return "Spectating";
            }

            if (map == null)
            {
                return "No map suggested";
            }

            Difficulty diff = map.Level.Difficulty;
            if (room.Settings.PerPlayerDifficulty
                && room.Options.TryGetValue(playerId, out PlayerOptions? own)
                && own.HasDifficulty
                && room.Selection != null
                && string.Equals(map.Level.LevelId, room.Selection.Level.LevelId, StringComparison.Ordinal))
            {
                diff = own.Difficulty;
            }

            string diffName = diff switch
            {
                Difficulty.Easy => "Easy",
                Difficulty.Normal => "Normal",
                Difficulty.Hard => "Hard",
                Difficulty.Expert => "Expert",
                Difficulty.ExpertPlus => "Expert+",
                _ => diff.ToString(),
            };

            string charName = string.IsNullOrEmpty(map.Level.Characteristic) ? "Standard" : map.Level.Characteristic;
            return $"{diffName} - {charName}";
        }

        private static List<XcIconId> CollectModifierIcons(RoomModel room, int playerId, Suggestion? suggestion)
        {
            ModifierFlags flags = ModifierFlags.None;
            SongSpeed speed = SongSpeed.Normal;

            if (room.Settings.PerPlayerModifiers
                && room.Options.TryGetValue(playerId, out PlayerOptions? own)
                && own.HasModifiers)
            {
                flags = own.Modifiers;
                speed = room.Selection?.SongSpeed ?? SongSpeed.Normal;
            }
            else if (suggestion?.HasModifiers == true)
            {
                flags = suggestion.Modifiers;
                speed = suggestion.SongSpeed;
            }
            else if (playerId == room.HostPlayerId && room.Selection != null)
            {
                flags = room.Selection.Modifiers;
                speed = room.Selection.SongSpeed;
            }

            var list = new List<XcIconId>();
            if ((flags & ModifierFlags.NoFail) != 0) list.Add(XcIconId.ModNoFail);
            if (speed == SongSpeed.Faster) list.Add(XcIconId.ModFasterSong);
            else if (speed == SongSpeed.Slower) list.Add(XcIconId.ModSlowerSong);
            else if (speed == SongSpeed.SuperFast) list.Add(XcIconId.ModSuperFastSong);
            if ((flags & ModifierFlags.DisappearingArrows) != 0) list.Add(XcIconId.ModDisappearingArrows);
            if ((flags & ModifierFlags.GhostNotes) != 0) list.Add(XcIconId.ModGhostNotes);
            if ((flags & ModifierFlags.NoBombs) != 0) list.Add(XcIconId.ModNoBombs);
            if ((flags & ModifierFlags.NoWalls) != 0) list.Add(XcIconId.ModNoWalls);
            if ((flags & ModifierFlags.NoArrows) != 0) list.Add(XcIconId.ModNoArrows);
            if ((flags & ModifierFlags.SmallNotes) != 0) list.Add(XcIconId.ModSmallNotes);
            if ((flags & ModifierFlags.ProMode) != 0) list.Add(XcIconId.ModProMode);
            if ((flags & ModifierFlags.StrictAngles) != 0) list.Add(XcIconId.ModStrictAngles);
            if ((flags & ModifierFlags.InstaFail) != 0) list.Add(XcIconId.ModOneLife);
            if ((flags & ModifierFlags.BatteryEnergy) != 0) list.Add(XcIconId.ModFourLives);
            if ((flags & ModifierFlags.ZenMode) != 0) list.Add(XcIconId.ModZenMode);
            return list;
        }

        private static (XcIconId Icon, string Label) ResolvePlatform(Platform platform, bool isLocalGamepad)
        {
            if (isLocalGamepad)
            {
                return (XcIconId.Gamepad, "Gamepad");
            }

            return platform switch
            {
                Platform.Oculus => (XcIconId.Meta, "Meta / Quest"),
                Platform.Steam => (XcIconId.Steam, "Steam PCVR"),
                _ => (XcIconId.Steam, "PC"),
            };
        }

        private static bool IsLocalGamepadActive()
        {
            try
            {
                bool hasGamepadMod = PluginManager.EnabledPlugins.Any(p =>
                    string.Equals(p.Id, "XC.Gamepad", StringComparison.OrdinalIgnoreCase));
                return hasGamepadMod && !InputDevices.GetDeviceAtXRNode(XRNode.Head).isValid;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static XcIconId StatusIconFor(PlayerStatusKind kind) => kind switch
        {
            PlayerStatusKind.Host => XcIconId.Crown,
            PlayerStatusKind.Ready => XcIconId.Check,
            PlayerStatusKind.Downloading => XcIconId.Download,
            PlayerStatusKind.Spectating => XcIconId.Eye,
            PlayerStatusKind.Issue => XcIconId.Warning,
            _ => XcIconId.Minus,
        };

        private static Func<XcPalette, Color> StatusColorFor(PlayerStatusKind kind) => kind switch
        {
            PlayerStatusKind.Host => p => p.Warning,
            PlayerStatusKind.Ready => p => p.Success,
            PlayerStatusKind.Downloading => p => p.Warning,
            PlayerStatusKind.Spectating => p => p.Info,
            PlayerStatusKind.Issue => p => p.Danger,
            _ => p => p.TextMuted,
        };

        private static string ModifierTooltip(XcIconId icon) => icon switch
        {
            XcIconId.ModNoFail => "No Fail",
            XcIconId.ModFasterSong => "Faster Song",
            XcIconId.ModSlowerSong => "Slower Song",
            XcIconId.ModSuperFastSong => "Super Fast Song",
            XcIconId.ModDisappearingArrows => "Disappearing Arrows",
            XcIconId.ModGhostNotes => "Ghost Notes",
            XcIconId.ModNoBombs => "No Bombs",
            XcIconId.ModNoWalls => "No Walls",
            XcIconId.ModStrictAngles => "Strict Angles",
            XcIconId.ModSmallNotes => "Small Notes",
            XcIconId.ModProMode => "Pro Mode",
            XcIconId.ModOneLife => "1 Life",
            XcIconId.ModFourLives => "4 Lives",
            XcIconId.ModNoArrows => "No Arrows",
            XcIconId.ModZenMode => "Zen Mode",
            _ => string.Empty,
        };
    }
}
