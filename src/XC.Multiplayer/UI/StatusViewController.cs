#nullable enable
using System;
using TMPro;
using UnityEngine;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;

namespace XC.Multiplayer.UI
{
    /// <summary>BSML-free XC.UI status screen showing connecting progress or disconnect/error notices.</summary>
    internal sealed class StatusViewController : XcViewController
    {
        private Action? _onButton;
        private string _title = "Connecting";
        private string _message = string.Empty;
        private bool _busy = true;
        private string _buttonText = "Cancel";
        private bool _built;

        private XcIcon? _icon;
        private XcBadge? _stateBadge;
        private XcText? _titleText;
        private XcText? _messageText;
        private XcButton? _actionBtn;

        /// <summary>Updates the displayed status card (safe to call before first activation).</summary>
        public void Show(string title, string message, bool busy, string buttonText, Action onButton, string? titleColor = null)
        {
            _title = title;
            _message = message;
            _busy = busy;
            _buttonText = buttonText;
            _onButton = onButton;
            if (_built)
            {
                SyncVisuals();
            }
        }

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Align(TextAnchor.MiddleCenter).Spacing(2f);

            var card = new XcCard(XcCardVariant.Default, XcRadius.Lg, name: "MpStatusCard")
                .Padding(5, 4)
                .Spacing(2.2f)
                .FitVertical();
            card.Width(84f);

            var headerRow = new XcHStack()
                .Spacing(2.0f)
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: false, height: false);
            headerRow.Height(6.0f);
            headerRow.ExpandWidth();

            _icon = new XcIcon(XcIconId.Info, 4.6f).Color(p => p.Info);
            _titleText = new XcText(_title, XcTextStyle.Title).Bold();
            _stateBadge = new XcBadge("CONNECTING", XcBadgeVariant.Info, showDot: true);
            headerRow.Add(_icon, _titleText, _stateBadge);

            _messageText = new XcText(_message, XcTextStyle.Body)
                .Wrap()
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.TextSecondary);
            _messageText.ExpandWidth();

            var btnRow = new XcHStack()
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: false, height: false);
            btnRow.Height(8.0f);
            btnRow.ExpandWidth();

            _actionBtn = new XcButton(_buttonText, XcButtonVariant.Secondary, XcButtonSize.Md)
                .OnClick(() => _onButton?.Invoke());
            _actionBtn.Width(28f);
            btnRow.Add(_actionBtn);

            card.Add(headerRow, new XcDivider(), _messageText, btnRow);
            root.Add(card);

            _built = true;
            SyncVisuals();
        }

        /// <inheritdoc />
        protected override void OnActivated(bool firstActivation)
        {
            if (_built)
            {
                SyncVisuals();
            }
        }

        private void SyncVisuals()
        {
            _icon?.SetIcon(_busy ? XcIconId.Info : XcIconId.Warning);
            _icon?.Color(_busy ? (Func<XcPalette, Color>)(p => p.Info) : (p => p.Danger));

            _stateBadge?.Set(_busy ? "CONNECTING" : "DISCONNECTED", _busy ? XcBadgeVariant.Info : XcBadgeVariant.Danger);

            if (_titleText != null)
            {
                _titleText.Text = _title;
                _titleText.Color(_busy ? (Func<XcPalette, Color>)(p => p.TextPrimary) : (p => p.Danger));
            }

            if (_messageText != null)
            {
                _messageText.Text = _message;
            }

            _actionBtn?.SetText(_buttonText);
            _actionBtn?.Variant(_busy ? XcButtonVariant.Secondary : XcButtonVariant.Primary);
            RebuildAllLayouts();
        }
    }
}
