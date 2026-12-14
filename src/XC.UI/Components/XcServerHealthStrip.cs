#nullable enable
using UnityEngine;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;

namespace XC.UI.Components
{
    /// <summary>Reachability state of an XC server transport endpoint (REST or ENet).</summary>
    public enum XcEndpointHealth
    {
        /// <summary>Not yet checked or currently checking.</summary>
        Checking = 0,

        /// <summary>Endpoint responded cleanly.</summary>
        Online = 1,

        /// <summary>Endpoint unreachable, timed out, or protocol mismatch.</summary>
        Offline = 2,
    }

    /// <summary>
    /// Compact horizontal status strip showing live green/red dot indicators for both
    /// <c>REST</c> (HTTP/HTTPS) and <c>ENet</c> (UDP) plus a hoverable <c>i</c> info badge
    /// explaining what each transport is used for.
    /// </summary>
    public sealed class XcServerHealthStrip : XcElement
    {
        private const string DefaultInfoTooltip =
            "REST (HTTP/HTTPS): Room list, lobby creation, map sharing & server info.\n" +
            "ENet (UDP): Real-time multiplayer gameplay sync & live voice chat.\n" +
            "Checked automatically every 12 seconds while this screen is open.";

        private readonly XcBadge _restBadge;
        private readonly XcBadge _enetBadge;
        private readonly XcElement _infoHit;

        /// <summary>Creates a live REST + ENet status strip with a hoverable info icon.</summary>
        public XcServerHealthStrip(Transform? parent = null, string? customInfoTooltip = null)
            : base("XcServerHealthStrip", parent)
        {
            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(0, 0, 0, 0);
            hlg.spacing = 1.2f;
            hlg.childAlignment = TextAnchor.MiddleRight;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            ContentSizeFitter fitter = GameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            _restBadge = new XcBadge("REST", XcBadgeVariant.Neutral, showDot: true, parent: Rect);
            _enetBadge = new XcBadge("ENet", XcBadgeVariant.Neutral, showDot: true, parent: Rect);

            // Subtle hover target wrapping the Info (i) icon so HoverHint triggers reliably in VR & desktop.
            var infoContainer = new XcHStack(Rect, "HealthInfoHint")
                .Align(TextAnchor.MiddleCenter)
                .ExpandChildren(width: false, height: false);
            infoContainer.Size(4.6f, 4.6f);
            infoContainer.Layout.minWidth = 4.6f;
            infoContainer.Layout.flexibleWidth = 0f;
            infoContainer.Add(new XcIcon(XcIconId.Info, 3.3f).Color(p => p.TextSecondary));
            infoContainer.Tooltip(string.IsNullOrWhiteSpace(customInfoTooltip) ? DefaultInfoTooltip : customInfoTooltip!);
            _infoHit = infoContainer;

            Height(5.0f);
            Layout.minHeight = 5.0f;
            Layout.flexibleHeight = 0f;

            UpdateStatus(XcEndpointHealth.Checking, "Checking REST...", XcEndpointHealth.Checking, "Checking ENet...");
        }

        /// <summary>Updates both REST and ENet indicator dots, optional latency labels, and hover tooltips.</summary>
        public void UpdateStatus(
            XcEndpointHealth rest,
            string restDetail,
            XcEndpointHealth enet,
            string enetDetail,
            int restMs = -1,
            int enetMs = -1)
        {
            string restLabel = rest switch
            {
                XcEndpointHealth.Online => restMs >= 0 ? $"REST {restMs}ms" : "REST",
                XcEndpointHealth.Offline => "REST",
                _ => "REST...",
            };
            string enetLabel = enet switch
            {
                XcEndpointHealth.Online => enetMs >= 0 ? $"ENet {enetMs}ms" : "ENet",
                XcEndpointHealth.Offline => "ENet",
                _ => "ENet...",
            };

            _restBadge.Set(restLabel, VariantFor(rest));
            _restBadge.Tooltip($"REST (HTTP/HTTPS): {restDetail}");

            _enetBadge.Set(enetLabel, VariantFor(enet));
            _enetBadge.Tooltip($"ENet (UDP): {enetDetail}");
        }

        /// <summary>Sets a custom hover tooltip on the info (<c>i</c>) icon.</summary>
        public XcServerHealthStrip SetInfoTooltip(string tooltip)
        {
            _infoHit.Tooltip(tooltip);
            return this;
        }

        private static XcBadgeVariant VariantFor(XcEndpointHealth state) => state switch
        {
            XcEndpointHealth.Online => XcBadgeVariant.Success,
            XcEndpointHealth.Offline => XcBadgeVariant.Danger,
            _ => XcBadgeVariant.Warning,
        };
    }
}
