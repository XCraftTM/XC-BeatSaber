#nullable enable
using System;
using TMPro;
using UnityEngine;
using XC.Core.Networking;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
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
    /// Native XC.UI Multiplayer landing screen: Create Server, Join via Code (with built-in
    /// XC.UI keyboard modal), Quick Play (difficulty picker modal), and Server Browser.
    /// </summary>
    internal sealed class XcModeSelectionViewController : XcViewController
    {
        private const float PageWidth = 104f;

        private static readonly string[] QuickPlayLabels =
        {
            "All Difficulties",
            "Easy",
            "Normal",
            "Hard",
            "Expert",
            "Expert+",
        };

        private static readonly DifficultyMask[] QuickPlayMasks =
        {
            DifficultyMask.All,
            DifficultyMask.Easy,
            DifficultyMask.Normal,
            DifficultyMask.Hard,
            DifficultyMask.Expert,
            DifficultyMask.ExpertPlus,
        };

        private MultiplayerSession _session = null!;
        private IXcServerHealthService _health = null!;
        private IDisposable? _healthWatch;

        private XcText? _serverUrlText;
        private XcServerHealthStrip? _healthStrip;
        private XcModal? _activeModal;

        /// <summary>Raised when the player clicks Server Browser.</summary>
        public event Action? ServerBrowserRequested;

        [Inject]
        public void Construct(MultiplayerSession session, IXcServerHealthService health)
        {
            _session = session;
            _health = health;
        }

        /// <summary>Closes any open Quick Play / Code modal; returns true if one was closed.</summary>
        public bool TryCloseModal()
        {
            if (_activeModal == null)
            {
                return false;
            }

            _activeModal.Close();
            _activeModal = null;
            return true;
        }

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Spacing(1.8f).Padding(0, 0, 1, 0);

            // 1. HERO HEADER CARD
            var heroCard = new XcCard(XcCardVariant.Default, XcRadius.Lg, name: "ModeHeroCard")
                .Padding(4, 2)
                .Spacing(0.4f)
                .FitVertical();
            heroCard.Width(PageWidth);

            var heroRow = new XcHStack()
                .Spacing(2.4f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            heroRow.ExpandWidth();

            var heroIcon = new XcIcon(XcIconId.Play, 6.2f).Color(p => p.AccentSecondary);
            var heroTextCol = new XcVStack()
                .Spacing(0.4f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: true, height: false);
            heroTextCol.ExpandWidth();

            var heroTitle = new XcText("XC Multiplayer", XcTextStyle.Title).Bold().Wrap(false);
            heroTitle.ExpandWidth();
            _serverUrlText = new XcText(string.Empty, XcTextStyle.Caption)
                .Wrap(false)
                .Color(p => p.TextSecondary);
            _serverUrlText.ExpandWidth();
            heroTextCol.Add(heroTitle, _serverUrlText);

            _healthStrip = new XcServerHealthStrip();
            heroRow.Add(heroIcon, heroTextCol, _healthStrip);
            heroCard.Add(heroRow);

            // 2. 2x2 ACTION GRID
            float cardWidth = (PageWidth - 2.6f) * 0.5f;

            var topRow = new XcHStack()
                .Spacing(2.6f)
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: false, height: false);
            topRow.Width(PageWidth);

            topRow.Add(
                BuildActionCard(
                    cardWidth,
                    XcIconId.Plus,
                    "Create Server",
                    "Host a private or public lobby with your saved defaults.",
                    "Create Server",
                    XcButtonVariant.Primary,
                    () => _session.CreateRoom()),
                BuildActionCard(
                    cardWidth,
                    XcIconId.Keyboard,
                    "Join via Code",
                    "Enter a friend's room code to jump straight into their lobby.",
                    "Join via Code",
                    XcButtonVariant.Secondary,
                    OpenCodeModal));

            var bottomRow = new XcHStack()
                .Spacing(2.6f)
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: false, height: false);
            bottomRow.Width(PageWidth);

            bottomRow.Add(
                BuildActionCard(
                    cardWidth,
                    XcIconId.Play,
                    "Quick Play",
                    "Matchmake into an open public lobby at your preferred difficulty.",
                    "Quick Play",
                    XcButtonVariant.Secondary,
                    OpenQuickPlayModal),
                BuildActionCard(
                    cardWidth,
                    XcIconId.Search,
                    "Server Browser",
                    "Browse all currently open public XC rooms and join with one click.",
                    "Server Browser",
                    XcButtonVariant.Secondary,
                    () => ServerBrowserRequested?.Invoke()));

            // 3. SUBTLE HINT FOOTER
            var hintText = new XcText(
                "Tip: Arena layout, compact menus, and server settings are on the left screen.",
                XcTextStyle.Caption)
                .Align(TextAlignmentOptions.Center)
                .Color(p => p.TextMuted);
            hintText.Width(PageWidth);

            root.Add(heroCard, topRow, bottomRow, hintText);
        }

        /// <inheritdoc />
        protected override void OnActivated(bool firstActivation)
        {
            _session.Changed -= OnSessionChanged;
            _session.Changed += OnSessionChanged;
            _health.Changed -= OnHealthChanged;
            _health.Changed += OnHealthChanged;
            _healthWatch?.Dispose();
            _healthWatch = _health.Watch(() => _session.Config.ServerUrl);
            RefreshHeader();
            ApplyHealthSnapshot(_health.GetSnapshot(_session.Config.ServerUrl));
        }

        /// <inheritdoc />
        protected override void OnDeactivated()
        {
            _session.Changed -= OnSessionChanged;
            _health.Changed -= OnHealthChanged;
            _healthWatch?.Dispose();
            _healthWatch = null;
            TryCloseModal();
        }

        private void OnSessionChanged()
        {
            RefreshHeader();
            ApplyHealthSnapshot(_health.GetSnapshot(_session.Config.ServerUrl));
        }

        private void OnHealthChanged(XcServerHealthSnapshot snapshot)
        {
            if (string.Equals(snapshot.ServerUrl, _session.Config.ServerUrl, StringComparison.OrdinalIgnoreCase))
            {
                ApplyHealthSnapshot(snapshot);
            }
        }

        private void ApplyHealthSnapshot(XcServerHealthSnapshot snapshot)
        {
            _healthStrip?.UpdateStatus(
                snapshot.Rest,
                snapshot.RestDetail,
                snapshot.Enet,
                snapshot.EnetDetail,
                snapshot.RestLatencyMs,
                snapshot.EnetLatencyMs);
        }

        private void RefreshHeader()
        {
            if (_serverUrlText == null)
            {
                return;
            }

            string url = string.IsNullOrWhiteSpace(_session.Config.ServerUrl) ? "not configured" : _session.Config.ServerUrl;
            _serverUrlText.Text = $"Server: {url}";
        }

        private static XcCard BuildActionCard(
            float width,
            XcIconId icon,
            string title,
            string description,
            string buttonLabel,
            XcButtonVariant variant,
            Action onClick)
        {
            var card = new XcCard(XcCardVariant.Default, XcRadius.Md, name: $"ModeCard_{title.Replace(" ", "")}")
                .Padding(3, 2)
                .Spacing(1.2f);
            card.Size(width, 20.0f);

            var titleRow = new XcHStack()
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            titleRow.ExpandWidth();

            var iconEl = new XcIcon(icon, 4.4f).Color(p => variant == XcButtonVariant.Primary ? p.AccentPrimary : p.AccentSecondary);
            var titleEl = new XcText(title, XcTextStyle.Subtitle).Bold().Wrap(false);
            titleEl.ExpandWidth();
            titleRow.Add(iconEl, titleEl);

            var descEl = new XcText(description, XcTextStyle.Caption)
                .Color(p => p.TextSecondary)
                .Wrap(true);
            descEl.ExpandWidth();
            descEl.Height(5.8f);

            var btn = new XcButton(buttonLabel, variant, XcButtonSize.Md, icon).OnClick(onClick);
            btn.ExpandWidth();

            card.Add(titleRow, descEl, new XcSpacer(), btn);
            return card;
        }

        private void OpenCodeModal()
        {
            TryCloseModal();
            _activeModal = ShowKeyboard(
                title: "Join Room by Code",
                initialValue: string.Empty,
                maxLength: 8,
                onSubmit: raw =>
                {
                    _activeModal = null;
                    string code = (raw ?? string.Empty).Trim().ToUpperInvariant();
                    if (!string.IsNullOrEmpty(code))
                    {
                        _session.JoinRoom(code);
                    }
                })
                .OnDismiss(() => _activeModal = null);
        }

        private void OpenQuickPlayModal()
        {
            TryCloseModal();

            int initialIdx = MaskToIndex(_session.Config.QuickPlayDifficulties);
            DifficultyMask chosenMask = QuickPlayMasks[initialIdx];

            var intro = new XcText(
                "Choose the difficulty range you want to matchmake into. XC Quick Play supports both OST and custom songs.",
                XcTextStyle.Body)
                .Color(p => p.TextSecondary)
                .Wrap(true);
            intro.ExpandWidth();

            var diffChoice = new XcChoice(QuickPlayLabels, initialIdx)
                .OnChange((idx, _) =>
                {
                    if (idx >= 0 && idx < QuickPlayMasks.Length)
                    {
                        chosenMask = QuickPlayMasks[idx];
                    }
                });
            diffChoice.Width(34f);

            var row = new XcSettingRow("Difficulty", diffChoice, "Matches any open room");

            var cancelBtn = new XcButton("Cancel", XcButtonVariant.Ghost, XcButtonSize.Md)
                .OnClick(() => TryCloseModal());
            cancelBtn.Width(20f);

            var joinBtn = new XcButton("Join Quick Play", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Play)
                .OnClick(() =>
                {
                    _session.Config.QuickPlayDifficulties = (byte)chosenMask;
                    _session.SaveConfig();
                    TryCloseModal();
                    _session.QuickPlay(chosenMask);
                });
            joinBtn.Width(32f);

            _activeModal = ShowModal("Quick Play", width: 88f, icon: XcIconId.Play)
                .OnDismiss(() => _activeModal = null)
                .AddBody(intro, row)
                .AddFooter(new XcSpacer(), cancelBtn, joinBtn);
        }

        private static int MaskToIndex(byte rawMask)
        {
            if (rawMask == 0 || rawMask == (byte)DifficultyMask.All)
            {
                return 0;
            }

            for (int i = 1; i < QuickPlayMasks.Length; i++)
            {
                if ((byte)QuickPlayMasks[i] == rawMask)
                {
                    return i;
                }
            }

            return 0;
        }
    }
}
