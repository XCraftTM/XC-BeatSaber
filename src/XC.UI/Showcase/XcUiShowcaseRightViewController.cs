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

namespace XC.UI.Showcase
{
    /// <summary>
    /// Right-screen demo for <see cref="XcUiShowcaseFlowCoordinator"/>: showcases a full-width
    /// <see cref="XcTable"/> Multiplayer Lobby Scoreboard (plus a switchable Post-Round Results table)
    /// mounted natively on Beat Saber's Right Screen (<see cref="XcScreenSlot.Right"/>).
    /// </summary>
    public sealed class XcUiShowcaseRightViewController : XcViewController
    {
        private XcState<int> _tableMode = new XcState<int>(0);
        private XcTable? _rosterTable;
        private XcTable? _resultsTable;
        private XcSegmentedTabs? _modeTabs;

        /// <summary>Binds the shared Right-Screen mode state (0 = Lobby Roster, 1 = Last Results).</summary>
        public void BindMode(XcState<int> sharedMode)
        {
            _tableMode = sharedMode;
        }

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            float contentWidth = Mathf.Min(SafeContentWidth, 96f);
            root.Spacing(1.4f).Padding(0, 0, 1, 0);

            // Header bar: title + player count on left, table mode switcher on right
            var header = new XcHStack(name: "RightScreenHeader")
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft);
            header.Size(contentWidth, 6.0f);
            header.Layout.minHeight = 6.0f;
            header.Layout.flexibleHeight = 0f;

            _modeTabs = new XcSegmentedTabs(new[] { "Lobby Roster", "Last Results" }, _tableMode.Value, XcTabVariant.Pill)
                .Bind(_tableMode);
            _modeTabs.Size(38f, 5.4f);

            header.Add(
                new XcIcon(XcIconId.Crown, 4.0f).Color(p => p.AccentSecondary),
                new XcText("Lobby Scoreboard", XcTextStyle.Subtitle).Bold(),
                new XcText("8 / 12", XcTextStyle.Caption).Color(p => p.TextMuted),
                new XcSpacer(),
                _modeTabs);

            // Table 1: Full Multiplayer Lobby Roster (Player, Suggested Map, Mods, Status, Ping)
            _rosterTable = new XcTable(
                new[]
                {
                    new XcTableColumn("Player", flex: 2.2f, alignment: TextAlignmentOptions.MidlineLeft),
                    new XcTableColumn("Suggested Map", flex: 2.5f, alignment: TextAlignmentOptions.MidlineLeft),
                    new XcTableColumn("Mods", width: 11f, alignment: TextAlignmentOptions.Midline),
                    new XcTableColumn("Status", width: 15f, alignment: TextAlignmentOptions.Midline),
                    new XcTableColumn("Ping", width: 10f, alignment: TextAlignmentOptions.MidlineRight),
                },
                bodyHeight: 54f,
                rowHeight: 8.2f,
                emptyMessage: "No players in lobby.");
            _rosterTable.Width(contentWidth);

            PopulateRoster(_rosterTable);

            // Table 2: Post-Round Results (#, Player, Score, Acc, Combo, Misses)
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

            var footer = new XcText("Click any player row to manage (Host) · XcScreenSlot.Right", XcTextStyle.Caption)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.TextMuted);
            footer.Width(contentWidth);

            root.Add(header, _rosterTable, _resultsTable, footer);

            _tableMode.Changed += ApplyMode;
            ApplyMode(_tableMode.Value);
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            _tableMode.Changed -= ApplyMode;
            base.OnDestroy();
        }

        private void ApplyMode(int mode)
        {
            if (_rosterTable != null)
            {
                _rosterTable.Visible(mode == 0);
            }

            if (_resultsTable != null)
            {
                _resultsTable.Visible(mode == 1);
            }

            RebuildAllLayouts();
        }

        private void PopulateRoster(XcTable table)
        {
            (string Name, string Platform, XcIconId PlatformIcon, string Song, string Diff, string Mods, string Status, string Ping, bool Host, bool Ready, bool Downloading)[] rows =
            {
                ("XCraftTM", "Steam PCVR - Host", XcIconId.Steam, "As The World Caves In", "Expert+ - 184 BPM", "NF", "Ready", "18 ms", true, true, false),
                ("NovaVR", "Quest 3", XcIconId.Meta, "Ghost (Camellia)", "Expert+ - 110 BPM", "—", "Ready", "24 ms", false, true, false),
                ("Lumi", "Gamepad", XcIconId.Gamepad, "Final Boss-Chan", "Expert - 212 BPM", "NF, FS", "DL 64%", "31 ms", false, false, true),
                ("Kairo", "Quest 3", XcIconId.Meta, "—", "Spectating", "—", "Spectate", "29 ms", false, true, false),
                ("Mira", "Steam PCVR", XcIconId.Steam, "Reality Check", "Expert+ - 160 BPM", "—", "Ready", "22 ms", false, true, false),
                ("SoraBeat", "Quest 2", XcIconId.Meta, "Light It Up", "Expert - 172 BPM", "NF", "Ready", "35 ms", false, true, false),
                ("Vex", "Gamepad", XcIconId.Gamepad, "Spin Eternally", "Hard - 190 BPM", "DA", "Not Ready", "19 ms", false, false, false),
                ("Taku", "Quest 3", XcIconId.Meta, "Crystalized", "Expert+ - 185 BPM", "—", "Ready", "27 ms", false, true, false),
            };

            foreach (var r in rows)
            {
                string playerName = r.Name;
                string playerMeta = $"{r.Platform} · {r.Status} · {r.Ping}";

                // Custom Player Cell: status/host icon + name row (with Platform icon) + platform caption
                var playerCell = new XcHStack()
                    .Spacing(1.4f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: true);
                var nameStack = new XcVStack()
                    .Spacing(0.0f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: true, height: false);
                nameStack.ExpandWidth();

                var nameRow = new XcHStack()
                    .Spacing(1.1f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: false);
                nameRow.Height(4.2f);
                nameRow.ExpandWidth();
                var platIcon = new XcIcon(r.PlatformIcon, 2.9f)
                    .Color(p => r.PlatformIcon == XcIconId.Meta ? p.AccentSecondary : p.TextSecondary);
                var nameText = new XcText(r.Name, XcTextStyle.Body).Bold().Wrap(false).Color(p => p.TextPrimary);
                nameText.ExpandWidth();
                nameRow.Add(platIcon, nameText);

                var platText = new XcText(r.Platform, XcTextStyle.Caption).FontSize(2.35f).Wrap(false).Color(p => r.Host ? p.Warning : p.TextMuted);
                platText.ExpandWidth();
                nameStack.Add(nameRow, platText);
                playerCell.Add(
                    new XcIcon(r.Host ? XcIconId.Crown : (r.Ready ? XcIconId.Check : XcIconId.User), 3.0f)
                        .Color(p => r.Host ? p.Warning : (r.Ready ? p.Success : p.TextMuted)),
                    nameStack);

                // Custom Map Cell: song title + difficulty caption
                var mapCell = new XcVStack()
                    .Spacing(0.0f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: true, height: false);
                var songText = new XcText(r.Song, XcTextStyle.Body).Wrap(false).Color(p => r.Song == "—" ? p.TextMuted : p.TextPrimary);
                songText.ExpandWidth();
                var diffText = new XcText(r.Diff, XcTextStyle.Caption).FontSize(2.35f).Wrap(false).Color(p => p.TextMuted);
                diffText.ExpandWidth();
                mapCell.Add(songText, diffText);

                // Status Cell: semantic color
                var statusCell = new XcText(r.Status, XcTextStyle.Caption)
                    .Bold()
                    .Align(TextAlignmentOptions.Midline)
                    .Wrap(false)
                    .Color(p => r.Downloading ? p.Warning : (r.Ready ? p.Success : p.TextMuted));

                table.AddRow(
                    new object?[] { playerCell, mapCell, r.Mods, statusCell, r.Ping },
                    onClick: () => OpenPlayerModal(playerName, playerMeta),
                    highlighted: r.Host);
            }
        }

        private void PopulateResults(XcTable table)
        {
            (string Rank, string Player, XcIconId PlatformIcon, string Score, string Acc, string Combo, string Misses, bool Highlight)[] results =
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
                string summary = $"{res.Rank} {res.Player} · {res.Score} ({res.Acc})";

                var playerCell = new XcHStack()
                    .Spacing(1.2f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: false);
                var pIcon = new XcIcon(res.PlatformIcon, 2.9f)
                    .Color(p => res.PlatformIcon == XcIconId.Meta ? p.AccentSecondary : p.TextSecondary);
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

        private void OpenPlayerModal(string playerName, string meta)
        {
            XcModal modal = ShowModal(playerName, width: 68f, icon: XcIconId.User);

            var actions = new XcHStack().Spacing(1.5f).ExpandChildren(width: true, height: false);
            actions.Add(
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

            modal.AddBody(new XcText(meta, XcTextStyle.Body), actions);
            modal.AddFooter(
                new XcSpacer(),
                new XcButton("Close", XcButtonVariant.Secondary, XcButtonSize.Md).OnClick(modal.Close).Width(20f));
        }
    }
}
