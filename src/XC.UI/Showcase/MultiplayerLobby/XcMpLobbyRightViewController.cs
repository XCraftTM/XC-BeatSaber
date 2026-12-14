#nullable enable
using System;
using TMPro;
using UnityEngine;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Overlays;
using XC.UI.Theme;

namespace XC.UI.Showcase.MultiplayerLobby
{
    /// <summary>
    /// Right screen of the redesigned XC Multiplayer Lobby UI:
    /// full-size 3-column <see cref="XcTable"/> Player List &amp; Last Results switcher:
    /// - Status (Host / Ready / Downloading / Spectating / Missing Map / Not Ready) shown purely via
    ///   color-coded leading icons (no wasted text Status column)
    /// - Compact ping tucked subtly under the player name next to the Steam / Meta / Gamepad platform icon
    /// - Wide Suggested Map column so full song titles remain completely legible without truncation
    /// - Real Beat Saber Modifier icons (No Fail, Faster Song, Disappearing Arrows, Ghost Notes, etc.)
    /// </summary>
    public sealed class XcMpLobbyRightViewController : XcViewController
    {
        private enum PlayerStatusKind
        {
            HostReady,
            Ready,
            NotReady,
            Downloading,
            Spectating,
            MissingMap,
        }

        private XcMpLobbyPreviewState _state = new XcMpLobbyPreviewState();
        private XcTable? _rosterTable;
        private XcTable? _resultsTable;

        /// <summary>Binds the shared 3-screen lobby preview state.</summary>
        public void BindState(XcMpLobbyPreviewState state) => _state = state;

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

            var modeTabs = new XcSegmentedTabs(new[] { "Players", "Last Results" }, _state.RightTableTab.Value, XcTabVariant.Pill)
                .Bind(_state.RightTableTab);
            modeTabs.Size(38f, 5.6f);

            header.Add(
                new XcIcon(XcIconId.Crown, 4.0f).Color(p => p.AccentSecondary),
                new XcText("Lobby Players", XcTextStyle.Subtitle).Bold(),
                new XcText("8 / 12", XcTextStyle.Caption).Color(p => p.TextMuted),
                new XcSpacer(),
                modeTabs);

            // 3 ultra-clean columns: Player (status icon + platform icon + tiny ping) | WIDE Suggested Map | Modifier Icons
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
            PopulateRoster(_rosterTable);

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
                emptyMessage: "No scores recorded yet.");
            _resultsTable.Width(contentWidth);
            PopulateResults(_resultsTable);

            var footer = new XcText("Click player for map pick, voice volume & moderation", XcTextStyle.Caption)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.TextMuted);
            footer.Width(contentWidth);

            root.Add(header, _rosterTable, _resultsTable, footer);

            _state.RightTableTab.Changed += ApplyMode;
            ApplyMode(_state.RightTableTab.Value);
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            _state.RightTableTab.Changed -= ApplyMode;
            base.OnDestroy();
        }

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

        private void ApplyMode(int mode)
        {
            _rosterTable?.Visible(mode == 0);
            _resultsTable?.Visible(mode == 1);
            RebuildAllLayouts();
        }

        private void PopulateRoster(XcTable table)
        {
            (string Name, string Platform, XcIconId PlatformIcon, string Song, string Author, string Diff, string Bpm, string Len, string Nps, string Notes, int DiffIdx, XcIconId[] ModIcons, PlayerStatusKind Status, string StatusNote, string Ping)[] rows =
            {
                ("XCraftTM", "Steam PCVR", XcIconId.Steam, "As The World Caves In", "Matt Maltese - Mawntee & Fatalution", "Expert+ - 184 BPM", "184", "3:28", "7.4", "1,482", 4, new[] { XcIconId.ModNoFail }, PlayerStatusKind.HostReady, "Host", "18ms"),
                ("NovaVR", "Quest 3", XcIconId.Meta, "Ghost (Camellia)", "Camellia - Official OST", "Expert+ - 110 BPM", "110", "5:31", "8.9", "2,410", 4, Array.Empty<XcIconId>(), PlayerStatusKind.Ready, string.Empty, "24ms"),
                ("Lumi", "Gamepad", XcIconId.Gamepad, "Final Boss-Chan", "Camellia - OST 5", "Expert - 212 BPM", "212", "4:12", "6.8", "1,690", 3, new[] { XcIconId.ModNoFail, XcIconId.ModFasterSong }, PlayerStatusKind.Downloading, "Share 64%", "31ms"),
                ("Kairo", "Quest 3", XcIconId.Meta, "—", string.Empty, "Spectating", "120", "0:00", "0.0", "0", 3, Array.Empty<XcIconId>(), PlayerStatusKind.Spectating, "Spectate", "29ms"),
                ("Mira", "Steam PCVR", XcIconId.Steam, "Reality Check Through The Skull", "DM DOKURO - Community", "Expert+ - 160 BPM", "160", "3:05", "7.1", "1,280", 4, new[] { XcIconId.ModGhostNotes }, PlayerStatusKind.Ready, string.Empty, "22ms"),
                ("SoraBeat", "Quest 2", XcIconId.Meta, "Light It Up", "Camellia - Extras", "Expert - 172 BPM", "172", "5:58", "6.2", "2,010", 3, new[] { XcIconId.ModNoFail, XcIconId.ModNoWalls }, PlayerStatusKind.Ready, string.Empty, "35ms"),
                ("Vex", "Gamepad", XcIconId.Gamepad, "Spin Eternally", "Camellia - OST 4", "Hard - 190 BPM", "190", "4:19", "4.8", "1,120", 2, new[] { XcIconId.ModDisappearingArrows }, PlayerStatusKind.NotReady, string.Empty, "19ms"),
                ("Taku", "Quest 3", XcIconId.Meta, "Crystalized", "Camellia - Extras", "Expert+ - 185 BPM", "185", "4:24", "7.6", "1,840", 4, new[] { XcIconId.ModNoBombs }, PlayerStatusKind.MissingMap, "Req: Noodle", "27ms"),
            };

            foreach (var r in rows)
            {
                var captured = r;
                bool isHost = r.Status == PlayerStatusKind.HostReady;

                // Leading status icon (signals Host / Ready / DL / Spectate / Missing / NotReady with zero text bloat)
                XcIconId statusIconId = r.Status switch
                {
                    PlayerStatusKind.HostReady => XcIconId.Crown,
                    PlayerStatusKind.Ready => XcIconId.Check,
                    PlayerStatusKind.Downloading => XcIconId.Download,
                    PlayerStatusKind.Spectating => XcIconId.Eye,
                    PlayerStatusKind.MissingMap => XcIconId.Warning,
                    _ => XcIconId.Minus,
                };

                Func<XcPalette, Color> statusColor = r.Status switch
                {
                    PlayerStatusKind.HostReady => p => p.Warning,
                    PlayerStatusKind.Ready => p => p.Success,
                    PlayerStatusKind.Downloading => p => p.Warning,
                    PlayerStatusKind.Spectating => p => p.Info,
                    PlayerStatusKind.MissingMap => p => p.Danger,
                    _ => p => p.TextMuted,
                };

                // Column 1: Status icon + Platform icon + Name + subtle compact ping/status subtitle
                var playerCell = new XcHStack()
                    .Spacing(1.5f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: true);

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
                var platIcon = new XcIcon(r.PlatformIcon, 3.0f)
                    .Color(p => r.PlatformIcon == XcIconId.Meta ? p.AccentSecondary : p.TextSecondary);
                var nameText = new XcText(r.Name, XcTextStyle.Body).Bold().Wrap(false).Color(p => p.TextPrimary);
                nameText.ExpandWidth();
                nameRow.Add(platIcon, nameText);

                string subLine = string.IsNullOrEmpty(r.StatusNote)
                    ? r.Ping
                    : $"{r.StatusNote} - {r.Ping}";
                var subText = new XcText(subLine, XcTextStyle.Caption)
                    .FontSize(2.45f)
                    .Wrap(false)
                    .Color(p => r.Status == PlayerStatusKind.Downloading || r.Status == PlayerStatusKind.HostReady
                        ? p.Warning
                        : (r.Status == PlayerStatusKind.MissingMap ? p.Danger : p.TextMuted));
                subText.ExpandWidth();

                nameStack.Add(nameRow, subText);
                var statusIconEl = new XcIcon(statusIconId, 3.3f).Color(statusColor);
                statusIconEl.Tooltip(r.Status switch
                {
                    PlayerStatusKind.HostReady => "Room Host - Ready",
                    PlayerStatusKind.Ready => "Ready",
                    PlayerStatusKind.Downloading => "Receiving map via BeatSaver / XC Map Share (SHA1 verified)",
                    PlayerStatusKind.Spectating => "Spectating",
                    PlayerStatusKind.MissingMap => "Missing map or required mods (stays in lobby, spectate disabled)",
                    _ => "Not Ready",
                });
                playerCell.Add(statusIconEl, nameStack);

                // Column 2: Extra-wide Suggested Map (full song name visible!)
                var mapCell = new XcVStack()
                    .Spacing(0.0f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: true, height: false);
                var songText = new XcText(r.Song, XcTextStyle.Body)
                    .Wrap(false)
                    .Color(p => r.Song == "—" ? p.TextMuted : p.TextPrimary);
                songText.ExpandWidth();
                var diffText = new XcText(r.Diff, XcTextStyle.Caption)
                    .FontSize(2.55f)
                    .Wrap(false)
                    .Color(p => p.TextMuted);
                diffText.ExpandWidth();
                mapCell.Add(songText, diffText);

                // Column 3: Beat Saber Modifier icons (NoFail, FasterSong, DisappearingArrows, GhostNotes, etc.)
                var modsCell = new XcHStack()
                    .Spacing(1.1f)
                    .Align(TextAnchor.MiddleCenter)
                    .ExpandChildren(width: false, height: false);
                if (r.ModIcons.Length == 0)
                {
                    modsCell.Add(new XcText("—", XcTextStyle.Caption).Color(p => p.TextMuted));
                }
                else
                {
                    foreach (XcIconId modIcon in r.ModIcons)
                    {
                        var ic = new XcIcon(modIcon, 3.3f).Color(p => p.AccentSecondary);
                        ic.Tooltip(ModifierTooltip(modIcon));
                        modsCell.Add(ic);
                    }
                }

                string modalStatus = string.IsNullOrEmpty(r.StatusNote) ? r.Status.ToString() : r.StatusNote;
                table.AddRow(
                    new object?[] { playerCell, mapCell, modsCell },
                    onClick: () => OpenPlayerModal(
                        captured.Name,
                        captured.Platform,
                        captured.PlatformIcon,
                        captured.Song,
                        captured.Author,
                        captured.Bpm,
                        captured.Len,
                        captured.Nps,
                        captured.Notes,
                        captured.DiffIdx,
                        modalStatus,
                        captured.Ping),
                    highlighted: isHost);
            }
        }

        private void PopulateResults(XcTable table)
        {
            (string Rank, string Player, XcIconId Icon, string Score, string Acc, string Combo, string Misses, bool Highlight)[] results =
            {
                ("#1", "XCraftTM", XcIconId.Steam, "1,084,210", "98.42%", "1,248", "FC", true),
                ("#2", "NovaVR", XcIconId.Meta, "1,051,890", "96.88%", "1,102", "1", false),
                ("#3", "Mira", XcIconId.Steam, "1,028,440", "95.30%", "894", "3", false),
                ("#4", "Taku", XcIconId.Meta, "996,120", "93.15%", "712", "5", false),
                ("#5", "SoraBeat", XcIconId.Meta, "942,500", "90.74%", "540", "8", false),
                ("#6", "Lumi", XcIconId.Gamepad, "884,310", "87.92%", "412", "12", false),
                ("#7", "Vex", XcIconId.Gamepad, "792,050", "82.10%", "280", "19", false),
                ("—", "Kairo (Spectator)", XcIconId.Meta, "—", "—", "—", "—", false),
            };

            foreach (var res in results)
            {
                string summary = $"{res.Rank} {res.Player} - {res.Score} ({res.Acc})";

                var playerCell = new XcHStack()
                    .Spacing(1.2f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: false);
                var pIcon = new XcIcon(res.Icon, 3.0f)
                    .Color(p => res.Icon == XcIconId.Meta ? p.AccentSecondary : p.TextSecondary);
                var pName = new XcText(res.Player, XcTextStyle.Body).Bold().Wrap(false).Color(p => p.TextPrimary);
                pName.ExpandWidth();
                playerCell.Add(pIcon, pName);

                var accText = new XcText(res.Acc, XcTextStyle.Body)
                    .Bold()
                    .Align(TextAlignmentOptions.MidlineRight)
                    .Wrap(false)
                    .Color(p => res.Highlight ? p.AccentSecondary : p.TextPrimary);

                var missText = new XcText(res.Misses, XcTextStyle.Body)
                    .Bold()
                    .Align(TextAlignmentOptions.MidlineRight)
                    .Wrap(false)
                    .Color(p => res.Misses == "FC" ? p.Success : p.TextSecondary);

                table.AddRow(
                    new object?[] { res.Rank, playerCell, res.Score, accText, res.Combo, missText },
                    onClick: () => ShowToast(summary, XcBadgeVariant.Info, 2.0f),
                    highlighted: res.Highlight);
            }
        }

        private void OpenPlayerModal(
            string playerName,
            string platform,
            XcIconId platformIcon,
            string song,
            string author,
            string bpm,
            string len,
            string nps,
            string notes,
            int diffIdx,
            string status,
            string ping)
        {
            float modalWidth = Mathf.Min(SafeContentWidth - 2f, 92f);
            XcModal modal = ShowModal(playerName, width: modalWidth, icon: platformIcon);

            modal.AddBody(
                new XcText($"{platform}  -  {status}  -  {ping}", XcTextStyle.Body).Color(p => p.TextSecondary));

            if (song != "—")
            {
                var pickBtn = new XcButton($"Pick Map: {song}", XcButtonVariant.Primary, XcButtonSize.Sm, XcIconId.Play)
                    .OnClick(() =>
                    {
                        modal.Close();
                        _state.SelectSong(song, author, bpm, len, nps, notes, diffIdx);
                        if (!_state.IsHost.Value)
                        {
                            _state.OwnSuggestion.Value = song;
                        }

                        ShowToast($"Picked {song}", XcBadgeVariant.Success, 1.6f);
                    });
                pickBtn.ExpandWidth();
                modal.AddBody(pickBtn);
            }

            // Local voice controls (available to EVERY player, not just host!)
            var volSlider = new XcSlider(0f, 200f, 100f, step: 10f, integerOnly: true, v => $"{v:0}%");
            volSlider.Width(54f);
            var muteToggle = new XcToggle(false);
            modal.AddBody(
                new XcDivider("VOICE CHAT"),
                new XcSettingRow("Player volume", volSlider),
                new XcSettingRow("Mute player locally", muteToggle));

            // Host-only moderation actions
            if (_state.IsHost.Value)
            {
                var modRow = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
                modRow.Add(
                    new XcButton("Make Host", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Crown)
                        .OnClick(() =>
                        {
                            modal.Close();
                            ShowToast($"{playerName} is now Host", XcBadgeVariant.Info);
                        }),
                    new XcButton("Kick", XcButtonVariant.Secondary, XcButtonSize.Md)
                        .OnClick(() =>
                        {
                            modal.Close();
                            ShowToast($"Kicked {playerName}", XcBadgeVariant.Warning);
                        }),
                    new XcButton("Ban", XcButtonVariant.Danger, XcButtonSize.Md, XcIconId.Warning)
                        .OnClick(() =>
                        {
                            modal.Close();
                            ShowConfirm(
                                "Ban Player?",
                                $"Permanently ban {playerName} from this lobby?",
                                "Ban",
                                () => ShowToast($"Banned {playerName}", XcBadgeVariant.Danger),
                                destructive: true);
                        }));

                modal.AddBody(new XcDivider("HOST MODERATION"), modRow);
            }

            modal.AddFooter(
                new XcSpacer(),
                new XcButton("Close", XcButtonVariant.Secondary, XcButtonSize.Md).OnClick(modal.Close).Width(20f));
        }
    }
}
