#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using XC.Core.Api;
using XC.Core.Modules;
using XC.Core.Networking;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;
using Zenject;

namespace XC.Core.UI
{
    /// <summary>
    /// BSML-free XC.UI Hub screen listing all installed XC modules with live status,
    /// instant enable/disable toggles, page/settings launch buttons, and live XC.UI theme switcher.
    /// </summary>
    internal sealed class ModuleListViewController : XcViewController
    {
        private const float PageWidth = 104f;

        private readonly List<ModuleRowBinding> _rows = new List<ModuleRowBinding>();
        private ModuleRegistry _registry = null!;
        private DiContainer _container = null!;
        private IXcServerSettings _serverSettings = null!;
        private IXcServerHealthService _health = null!;
        private IDisposable? _healthWatch;
        private bool _built;
        private bool _suppressCallbacks;

        private XcBadge? _countBadge;
        private XcChoice? _themeChoice;
        private XcScrollArea? _moduleScroll;
        private XcServerHealthStrip? _healthStrip;

        /// <summary>Raised when a module page button was pressed (flow coordinator type).</summary>
        public event Action<Type>? PageRequested;

        /// <summary>Raised when a module's settings (gear) button was pressed (title, view controller type).</summary>
        public event Action<string, Type>? SettingsRequested;

        /// <summary>Raised when the user clicks "UI Kit Showcase" to open the 3-screen XC.UI playground.</summary>
        public event Action? ShowcaseRequested;

        /// <summary>Raised when the user clicks "MP Lobby UI" to preview the redesigned 3-screen Multiplayer Lobby.</summary>
        public event Action? MpLobbyPreviewRequested;

        [Inject]
        public void Construct(ModuleRegistry registry, DiContainer container, IXcServerSettings serverSettings, IXcServerHealthService health)
        {
            _registry = registry;
            _container = container;
            _serverSettings = serverSettings;
            _health = health;
        }

        /// <summary>The menu container, used to resolve module flow coordinators.</summary>
        public DiContainer MenuContainer => _container;

        /// <summary>Registry backing the list (for error reporting).</summary>
        public ModuleRegistry Registry => _registry;

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Spacing(1.6f).Padding(0, 0, 1, 0);

            // 1. TOP HEADER BAR (XC Hub + Active count + Accent Theme picker)
            var topBar = new XcHStack(name: "XcHubHeader")
                .Spacing(1.8f)
                .Align(TextAnchor.MiddleLeft);
            topBar.Size(PageWidth, 6.4f);
            topBar.Layout.minHeight = 6.4f;
            topBar.Layout.flexibleHeight = 0f;

            _countBadge = new XcBadge("0 ACTIVE", XcBadgeVariant.Accent, showDot: true);

            string[] themeNames = XcThemePresets.All.Select(t => t.Name).ToArray();
            int themeIdx = FindCurrentThemeIndex();
            _themeChoice = new XcChoice(themeNames, themeIdx)
                .OnChange((idx, _) =>
                {
                    if (_suppressCallbacks || idx < 0 || idx >= XcThemePresets.All.Count) return;
                    XcPalette chosen = XcThemePresets.All[idx];
                    _registry.SetUiTheme(chosen.Id);
                    ShowToast($"Theme: {chosen.Name}", XcBadgeVariant.Info, 1.4f);
                });
            _themeChoice.Size(30f, 5.6f);
            _themeChoice.Tooltip("Change accent theme across all XC.UI screens");

            topBar.Add(
                new XcIcon(XcIconId.Sliders, 4.0f).Color(p => p.AccentSecondary),
                new XcText("XC Modules", XcTextStyle.Title).Bold(),
                _countBadge,
                new XcSpacer(),
                new XcText("Theme", XcTextStyle.Caption).Color(p => p.TextMuted),
                _themeChoice);

            // 2. MODULE LIST (scrollable glassy cards)
            _moduleScroll = new XcScrollArea(height: 55f, showBackground: false);
            _moduleScroll.Width(PageWidth);

            // 3. FOOTER BAR (Live Server REST/ENet health + Preview / Showcase)
            var footer = new XcHStack(name: "XcHubFooter")
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft);
            footer.Size(PageWidth, 6.2f);
            footer.Layout.minHeight = 6.2f;
            footer.Layout.flexibleHeight = 0f;

            var serverLbl = new XcText("Server:", XcTextStyle.Caption).Color(p => p.TextMuted);
            _healthStrip = new XcServerHealthStrip();

            var showcaseBtn = new XcButton("UI Kit Showcase", XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Sliders)
                .OnClick(() => ShowcaseRequested?.Invoke());
            showcaseBtn.Width(24f);

            var mpPreviewBtn = new XcButton("MP Preview", XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Eye)
                .OnClick(() => MpLobbyPreviewRequested?.Invoke());
            mpPreviewBtn.Width(19f);

            footer.Add(serverLbl, _healthStrip, new XcSpacer(), mpPreviewBtn, showcaseBtn);

            root.Add(topBar, _moduleScroll, footer);

            _registry.Changed += OnRegistryChanged;
            _built = true;
            BuildModuleRows();
            RefreshAll();
        }

        /// <inheritdoc />
        protected override void OnActivated(bool firstActivation)
        {
            _health.Changed -= OnHealthChanged;
            _health.Changed += OnHealthChanged;
            _healthWatch?.Dispose();
            _healthWatch = _health.Watch(() => _serverSettings.ServerUrl);
            ApplyHealthSnapshot(_health.GetSnapshot(_serverSettings.ServerUrl));

            if (_built)
            {
                RefreshAll();
            }
        }

        /// <inheritdoc />
        protected override void OnDeactivated()
        {
            _health.Changed -= OnHealthChanged;
            _healthWatch?.Dispose();
            _healthWatch = null;
        }

        private void OnHealthChanged(XcServerHealthSnapshot snapshot)
        {
            if (string.Equals(snapshot.ServerUrl, _serverSettings.ServerUrl, StringComparison.OrdinalIgnoreCase))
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

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            base.OnDestroy();
            _health.Changed -= OnHealthChanged;
            _healthWatch?.Dispose();
            _healthWatch = null;
            if (_registry != null)
            {
                _registry.Changed -= OnRegistryChanged;
            }

            ClearRows();
            base.OnDestroy();
        }

        private void OnRegistryChanged()
        {
            if (_built)
            {
                RefreshAll();
            }
        }

        private void BuildModuleRows()
        {
            if (_moduleScroll == null)
            {
                return;
            }

            ClearRows();
            _moduleScroll.Content.ClearChildren();

            if (_registry.Modules.Count == 0)
            {
                var emptyCard = new XcCard(XcCardVariant.Default, XcRadius.Md).Padding(4, 3).FitVertical();
                emptyCard.ExpandWidth();
                emptyCard.Add(new XcText("No XC modules installed.", XcTextStyle.Body)
                    .Align(TextAlignmentOptions.Midline)
                    .Color(p => p.TextMuted));
                _moduleScroll.Add(emptyCard);
                return;
            }

            foreach (ModuleDescriptor desc in _registry.Modules)
            {
                ModuleDescriptor captured = desc;
                IXcModuleStatus? status = StatusOf(captured);

                var card = new XcCard(XcCardVariant.Default, XcRadius.Md, name: $"ModuleCard_{captured.Module.Id}")
                    .Padding(3, 2)
                    .Spacing(0f)
                    .FitVertical();
                card.ExpandWidth();

                var row = new XcHStack()
                    .Spacing(2.2f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: false);
                row.ExpandWidth();

                var icon = new XcIcon(IconForModule(captured.Module.Id), 4.6f)
                    .Color(p => p.AccentSecondary);

                var infoCol = new XcVStack()
                    .Spacing(0.3f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: true, height: false);
                infoCol.ExpandWidth();

                var titleRow = new XcHStack()
                    .Spacing(1.6f)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: false);
                titleRow.Height(6.2f);
                titleRow.ExpandWidth();

                var nameLabel = new XcText(captured.Module.DisplayName, XcTextStyle.Subtitle).Bold();
                var versionBadge = new XcBadge($"v{captured.Version}", XcBadgeVariant.Neutral);
                var statusLabel = new XcText(string.Empty, XcTextStyle.Caption).Wrap(false).Color(p => p.TextSecondary);
                statusLabel.ExpandWidth();
                titleRow.Add(nameLabel, versionBadge, statusLabel);

                var descLabel = new XcText(captured.Module.Description, XcTextStyle.Caption)
                    .Wrap(false)
                    .Color(p => p.TextSecondary);
                descLabel.ExpandWidth();

                infoCol.Add(titleRow, descLabel);

                // Action controls on the right
                XcButton? openBtn = null;
                if (captured.MenuPages.Count > 0)
                {
                    string pageTitle = captured.MenuPages[0].Title;
                    Type flowType = captured.MenuPages[0].FlowCoordinatorType;
                    openBtn = new XcButton(pageTitle, XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Play)
                        .OnClick(() =>
                        {
                            if (captured.State == ModuleState.Enabled)
                            {
                                PageRequested?.Invoke(flowType);
                            }
                        });
                    openBtn.Width(24f);
                }

                XcButton? settingsBtn = null;
                if (captured.SettingsViews.Count > 0)
                {
                    string settingsTitle = $"{captured.Module.DisplayName} - {captured.SettingsViews[0].Title}";
                    Type vcType = captured.SettingsViews[0].ViewControllerType;
                    settingsBtn = new XcButton(string.Empty, XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Gear)
                        .OnClick(() =>
                        {
                            if (captured.State == ModuleState.Enabled)
                            {
                                SettingsRequested?.Invoke(settingsTitle, vcType);
                            }
                        });
                    settingsBtn.Size(7.4f, 7.4f);
                    settingsBtn.Tooltip($"Module settings: {captured.Module.DisplayName}");
                }

                var toggle = new XcToggle(captured.State == ModuleState.Enabled)
                    .OnChange(v =>
                    {
                        if (_suppressCallbacks) return;
                        _registry.SetEnabled(captured.Module.Id, v);
                    });

                row.Add(icon, infoCol);
                if (openBtn != null) row.Add(openBtn);
                if (settingsBtn != null) row.Add(settingsBtn);
                row.Add(toggle);

                card.Add(row);
                _moduleScroll.Add(card);

                var binding = new ModuleRowBinding(captured, status, versionBadge, statusLabel, descLabel, openBtn, settingsBtn, toggle);
                _rows.Add(binding);
            }
        }

        private void RefreshAll()
        {
            _suppressCallbacks = true;
            try
            {
                int enabledCount = _registry.Modules.Count(m => m.State == ModuleState.Enabled);
                _countBadge?.Set($"{enabledCount} / {_registry.Modules.Count} ACTIVE",
                    enabledCount > 0 ? XcBadgeVariant.Success : XcBadgeVariant.Neutral);

                _themeChoice?.Select(FindCurrentThemeIndex(), notify: false);

                foreach (ModuleRowBinding row in _rows)
                {
                    row.Refresh();
                }
            }
            finally
            {
                _suppressCallbacks = false;
            }

            RebuildAllLayouts();
        }

        private void ClearRows()
        {
            foreach (ModuleRowBinding row in _rows)
            {
                row.Dispose();
            }

            _rows.Clear();
        }

        private IXcModuleStatus? StatusOf(ModuleDescriptor module) =>
            module.StatusProviderType == null ? null : _container.TryResolve(module.StatusProviderType) as IXcModuleStatus;

        private static int FindCurrentThemeIndex()
        {
            string currentId = XcThemeManager.Current.Id;
            for (int i = 0; i < XcThemePresets.All.Count; i++)
            {
                if (string.Equals(XcThemePresets.All[i].Id, currentId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return 0;
        }

        private static XcIconId IconForModule(string id)
        {
            if (id.IndexOf("Multiplayer", StringComparison.OrdinalIgnoreCase) >= 0) return XcIconId.Crown;
            if (id.IndexOf("Voice", StringComparison.OrdinalIgnoreCase) >= 0) return XcIconId.Mic;
            if (id.IndexOf("Gamepad", StringComparison.OrdinalIgnoreCase) >= 0) return XcIconId.Gamepad;
            return XcIconId.Sliders;
        }

        private sealed class ModuleRowBinding : IDisposable
        {
            private readonly ModuleDescriptor _descriptor;
            private readonly IXcModuleStatus? _status;
            private readonly XcBadge _versionBadge;
            private readonly XcText _statusLabel;
            private readonly XcText _descLabel;
            private readonly XcButton? _openBtn;
            private readonly XcButton? _settingsBtn;
            private readonly XcToggle _toggle;

            public ModuleRowBinding(
                ModuleDescriptor descriptor,
                IXcModuleStatus? status,
                XcBadge versionBadge,
                XcText statusLabel,
                XcText descLabel,
                XcButton? openBtn,
                XcButton? settingsBtn,
                XcToggle toggle)
            {
                _descriptor = descriptor;
                _status = status;
                _versionBadge = versionBadge;
                _statusLabel = statusLabel;
                _descLabel = descLabel;
                _openBtn = openBtn;
                _settingsBtn = settingsBtn;
                _toggle = toggle;

                if (_status != null)
                {
                    _status.StatusChanged += Refresh;
                }
            }

            public void Refresh()
            {
                bool enabled = _descriptor.State == ModuleState.Enabled;
                bool failed = _descriptor.State == ModuleState.Failed;

                if (failed)
                {
                    _versionBadge.Set("ERROR", XcBadgeVariant.Danger);
                }
                else
                {
                    _versionBadge.Set($"v{_descriptor.Version}", XcBadgeVariant.Neutral);
                }

                string statusText = enabled ? (_status?.StatusText ?? string.Empty) : "Disabled";
                _statusLabel.Text = statusText;
                _statusLabel.Color(p => enabled ? p.Info : p.TextMuted);

                _descLabel.Text = _descriptor.FailureReason ?? _descriptor.Module.Description;
                _descLabel.Color(p => failed ? p.Danger : p.TextSecondary);

                _openBtn?.Interactable(enabled);
                _settingsBtn?.Interactable(enabled);
                _toggle.SetValue(enabled, notify: false);
                _toggle.Interactable(!failed);
            }

            public void Dispose()
            {
                if (_status != null)
                {
                    _status.StatusChanged -= Refresh;
                }
            }
        }
    }
}
