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
    /// full-size <see cref="XcTable"/> Player List &amp; Last Results switcher with Steam / Meta / Gamepad
    /// platform icons, clickable Suggested Map (picks map straight into Center Stage), and clickable Player row
    /// opening the Player Info, local Voice Volume/Mute, and Host Moderation modal.
    /// </summary>
    public sealed class XcMpLobbyRightViewController : XcViewController
    {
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
            header.Size(contentWidth, 6.0f);
            header.Layout.minHeight = 6.0f;
            header.Layout.flexibleHeight = 0f;

            var modeTabs = new XcSegmentedTabs(new[] { "Players", "Last Results" }, _state.RightTableTab.Value, XcTabVariant.Pill)
                .Bind(_state.RightTableTab);
            modeTabs.Size(36f, 5.4f);

            header.Add(
                new XcIcon(XcIconId.Crown, 3.8f).Color(p => p.AccentSecondary),
                new XcText("Lobby Players", XcTextStyle.Subtitle).Bold(),
                new XcText("8 / 12", XcTextStyle.Caption).Color(p => p.TextMuted),
                new XcSpacer(),
                modeTabs);

            _rosterTable = new XcTable(
                new[]
                {
                    new XcTableColumn("Player", flex: 2.2f, alignment: TextAlignmentOptions.MidlineLeft),
                    new XcTableColumn("Suggested Map", flex: 2.5f, alignment: TextAlignmentOptions.MidlineLeft),
                    new XcTableColumn("Mods", width: 10.5f, alignment: TextAlignmentOptions.Midline),
                    new XcTableColumn("Status", width: 14.5f, alignment: TextAlignmentOptions.Midline),
                    new XcTableColumn("Ping", width: 9.5f, alignment: TextAlignmentOptions.MidlineRight),
                },
                bodyHeight: 54f,
                rowHeight: 8.2f,
                emptyMessage: "No players in lobby.");
            _rosterTable.Width(contentWidth);
            PopulateRoster(_rosterTable);

            _resultsTable = new XcTable(
                new[]
                {
                    new XcTableColumn("#", width: 6f, alignment: TextAlignmentOptions.Midline),
                    new XcTableColumn("Player", flex: 2.4f, alignment: TextAlignmentOptions.MidlineLeft),
                    new XcTableColumn("Score", width: 15f, alignment: TextAlignmentOptions.MidlineRight),
                    new XcTableColumn("Acc", width: 12f, alignment: TextAlignmentOptions.MidlineRight),
                    new XcTableColumn("Combo", width: 10f, alignment: TextAlignmentOptions.MidlineRight),
                    new XcTableColumn("Misses", width: 9f, alignment: TextAlignmentOptions.MidlineRight),
                },
                bodyHeight: 54f,
                rowHeight: 6.6f,
                emptyMessage: "No scores recorded yet.");
            _resultsTable.Width(contentWidth);
            PopulateResults(_resultsTable);

            var footer = new XcText("Click player for info / voice / moderation - Click map to pick", XcTextStyle.Caption)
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

        private void ApplyMode(int mode)
        {
            _rosterTable?.Visible(mode == 0);
            _resultsTable?.Visible(mode == 1);
            RebuildAllLayouts();
        }

        private void PopulateRoster(XcTable table)
        {
            (string Name, string Platform, XcIconId Icon, string Song, string Author, string Diff, string Bpm, string Len, string Nps, string Notes, int DiffIdx, string Mods, string Status, string Ping, bool Host, bool Ready, bool Dl)[] rows =
            {
                ("XCraftTM", "Steam PCVR - Host", XcIconId.Steam, "As The World Caves In", "Matt Maltese - Mawntee & Fatalution", "Expert+ - 184 BPM", "184", "3:28", "7.4", "1,482", 4, "NF", "Ready", "18 ms", true, true, false),
                ("NovaVR", "Quest 3", XcIconId.Meta, "Ghost (Camellia)", "Camellia - Official OST", "Expert+ - 110 BPM", "110", "5:31", "8.9", "2,410", 4, "—", "Ready", "24 ms", false, true, false),
                ("Lumi", "Gamepad", XcIconId.Gamepad, "Final Boss-Chan", "Camellia - OST 5", "Expert - 212 BPM", "212", "4:12", "6.8", "1,690", 3, "NF, FS", "DL 64%", "31 ms", false, false, true),
                ("Kairo", "Quest 3", XcIconId.Meta, "—", string.Empty, "Spectating", "120", "0:00", "0.0", "0", 3, "—", "Spectate", "29 ms", false, true, false),
                ("Mira", "Steam PCVR", XcIconId.Steam, "Reality Check", "DM DOKURO - Community", "Expert+ - 160 BPM", "160", "3:05", "7.1", "1,280", 4, "—", "Ready", "22 ms", false, true, false),
                ("SoraBeat", "Quest 2", XcIconId.Meta, "Light It Up", "Camellia - Extras", "Expert - 172 BPM", "172", "5:58", "6.2", "2,010", 3, "NF", "Ready", "35 ms", false, true, false),
                ("Vex", "Gamepad", XcIconId.Gamepad, "Spin Eternally", "Camellia - OST 4", "Hard - 190 BPM", "190", "4:19", "4.8", "1,120", 2, "DA", "Not Ready", "19 ms", false, false, false),
                ("Taku", "Quest 3", XcIconId.Meta, "Crystalized", "Camellia - Extras", "Expert+ - 185 BPM", "185", "4:24", "7.6", "1,840", 4, "—", "Ready", "27 ms", false, true, false),
            };

            foreach (var r in rows)
            {
                var captured = r;

                var playerCell = new XcHStack()
                    .Spacing(1.3f)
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
                nameRow.Height(4.2f);
                nameRow.ExpandWidth();
                var platIcon = new XcIcon(r.Icon, 2.8f)
                    .Color(p => r.Icon == XcIconId.Meta ? p.AccentSecondary : p.TextSecondary);
                var nameText = new XcText(r.Name, XcTextStyle.Body).Bold().Wrap(false).Color(p => p.TextPrimary);
                nameText.ExpandWidth();
                nameRow.Add(platIcon, nameText);

                var platText = new XcText(r.Platform, XcTextStyle.Caption).FontSize(2.35f).Wrap(false).Color(p => r.Host ? p.Warning : p.TextMuted);
                platText.ExpandWidth();
                nameStack.Add(nameRow, platText);
                playerCell.Add(
                    new XcIcon(r.Host ? XcIconId.Crown : (r.Ready ? XcIconId.Check : XcIconId.User), 2.9f)
                        .Color(p => r.Host ? p.Warning : (r.Ready ? p.Success : p.TextMuted)),
                    nameStack);

                var mapCell = new XcVStack()
                    .Spacing(0.0f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: true, height: false);
                var songText = new XcText(r.Song, XcTextStyle.Body).Wrap(false).Color(p => r.Song == "—" ? p.TextMuted : p.TextPrimary);
                songText.ExpandWidth();
                var diffText = new XcText(r.Diff, XcTextStyle.Caption).FontSize(2.35f).Wrap(false).Color(p => p.TextMuted);
                diffText.ExpandWidth();
                mapCell.Add(songText, diffText);

                var statusCell = new XcText(r.Status, XcTextStyle.Caption)
                    .Bold()
                    .Align(TextAlignmentOptions.Midline)
                    .Wrap(false)
                    .Color(p => r.Dl ? p.Warning : (r.Ready ? p.Success : p.TextMuted));

                table.AddRow(
                    new object?[] { playerCell, mapCell, r.Mods, statusCell, r.Ping },
                    onClick: () => OpenPlayerModal(captured.Name, captured.Platform, captured.Icon, captured.Song, captured.Author, captured.Bpm, captured.Len, captured.Nps, captured.Notes, captured.DiffIdx, captured.Status, captured.Ping),
                    highlighted: r.Host);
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
                var pIcon = new XcIcon(res.Icon, 2.8f)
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
            XcModal modal = ShowModal(playerName, width: 72f, icon: platformIcon);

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
