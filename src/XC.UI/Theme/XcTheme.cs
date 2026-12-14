#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using XC.UI.Math;

namespace XC.UI.Theme
{
    /// <summary>Consistent spacing scale (in Beat Saber UI units).</summary>
    public static class XcSpacing
    {
        /// <summary>Extra-small spacing (1 unit).</summary>
        public const float Xs = 1f;

        /// <summary>Small spacing (2 units).</summary>
        public const float Sm = 2f;

        /// <summary>Medium spacing (3 units).</summary>
        public const float Md = 3f;

        /// <summary>Large spacing (4 units).</summary>
        public const float Lg = 4f;

        /// <summary>Extra-large spacing (6 units).</summary>
        public const float Xl = 6f;
    }

    /// <summary>Consistent typography scale for XC.UI text elements.</summary>
    public enum XcTextStyle
    {
        /// <summary>Hero display heading (5.8).</summary>
        Hero,

        /// <summary>Section or modal title (4.6).</summary>
        Title,

        /// <summary>Card or group heading (3.9).</summary>
        Subtitle,

        /// <summary>Control or setting label (3.4).</summary>
        Label,

        /// <summary>Standard body copy (3.1).</summary>
        Body,

        /// <summary>Muted helper text / metadata (2.7).</summary>
        Caption,
    }

    /// <summary>Corner rounding size for XC.UI cards and buttons.</summary>
    public enum XcRadius
    {
        /// <summary>Subtle rounding (buttons, keys, inputs).</summary>
        Sm,

        /// <summary>Medium rounding (cards, panels).</summary>
        Md,

        /// <summary>Generous rounding (modals).</summary>
        Lg,

        /// <summary>Full capsule/pill rounding (toggles, compact pills).</summary>
        Pill,
    }

    /// <summary>
    /// Disciplined, Beat-Saber-aligned visual tokens: neutral dark graphite surfaces,
    /// subtle white hairline borders, and a single consistent solid accent color.
    /// </summary>
    public sealed class XcPalette
    {
        /// <summary>Unique preset identifier.</summary>
        public string Id { get; }

        /// <summary>Human-readable display name.</summary>
        public string Name { get; }

        /// <summary>Base panel fill (deep neutral dark charcoal).</summary>
        public Color Canvas { get; }

        /// <summary>Primary card surface fill.</summary>
        public Color Surface { get; }

        /// <summary>Elevated surface fill (modals, nested cards).</summary>
        public Color SurfaceElevated { get; }

        /// <summary>Interactive control resting fill.</summary>
        public Color ControlBg { get; }

        /// <summary>Interactive control hovered fill.</summary>
        public Color ControlHover { get; }

        /// <summary>Interactive control pressed fill.</summary>
        public Color ControlPressed { get; }

        /// <summary>Subtle resting hairline border.</summary>
        public Color Border { get; }

        /// <summary>Focused / hovered border.</summary>
        public Color BorderHighlight { get; }

        /// <summary>Single primary solid accent color.</summary>
        public Color AccentPrimary { get; }

        /// <summary>Slightly brighter accent highlight (text/hover tint).</summary>
        public Color AccentSecondary { get; }

        /// <summary>Primary crisp white text.</summary>
        public Color TextPrimary { get; }

        /// <summary>Secondary neutral grey text.</summary>
        public Color TextSecondary { get; }

        /// <summary>Muted caption/disabled text.</summary>
        public Color TextMuted { get; }

        /// <summary>Positive / Ready / Confirm color.</summary>
        public Color Success { get; }

        /// <summary>Warning / Host color.</summary>
        public Color Warning { get; }

        /// <summary>Destructive / Danger / Error color.</summary>
        public Color Danger { get; }

        /// <summary>Informational accent color.</summary>
        public Color Info { get; }

        /// <summary>Modal backdrop veil.</summary>
        public Color OverlayDim { get; }

        /// <summary>Creates a theme palette.</summary>
        public XcPalette(
            string id,
            string name,
            Color canvas,
            Color surface,
            Color surfaceElevated,
            Color controlBg,
            Color controlHover,
            Color controlPressed,
            Color border,
            Color borderHighlight,
            Color accentPrimary,
            Color accentSecondary,
            Color textPrimary,
            Color textSecondary,
            Color textMuted,
            Color success,
            Color warning,
            Color danger,
            Color info,
            Color overlayDim)
        {
            Id = id;
            Name = name;
            Canvas = canvas;
            Surface = surface;
            SurfaceElevated = surfaceElevated;
            ControlBg = controlBg;
            ControlHover = controlHover;
            ControlPressed = controlPressed;
            Border = border;
            BorderHighlight = borderHighlight;
            AccentPrimary = accentPrimary;
            AccentSecondary = accentSecondary;
            TextPrimary = textPrimary;
            TextSecondary = textSecondary;
            TextMuted = textMuted;
            Success = success;
            Warning = warning;
            Danger = danger;
            Info = info;
            OverlayDim = overlayDim;
        }

        /// <summary>Parses a hex string (<c>#RRGGBB</c> or <c>#RRGGBBAA</c>) into a Unity <see cref="Color"/>.</summary>
        public static Color Hex(string hex)
        {
            if (XcUiMath.TryParseHexRgba(hex, out float r, out float g, out float b, out float a))
            {
                return new Color(r, g, b, a);
            }

            return Color.white;
        }

        /// <summary>Returns <paramref name="c"/> with a modified alpha channel.</summary>
        public static Color WithAlpha(Color c, float alpha) => new Color(c.r, c.g, c.b, alpha);

        /// <summary>Returns the font size for a semantic <see cref="XcTextStyle"/>.</summary>
        public static float FontSizeFor(XcTextStyle style) => style switch
        {
            XcTextStyle.Hero => 5.6f,
            XcTextStyle.Title => 4.7f,
            XcTextStyle.Subtitle => 4.1f,
            XcTextStyle.Label => 3.7f,
            XcTextStyle.Body => 3.45f,
            XcTextStyle.Caption => 3.05f,
            _ => 3.45f,
        };
    }

    /// <summary>
    /// Built-in consistent XC themes: all share the same calm Beat Saber dark graphite surfaces
    /// and subtle neutral borders, changing only the single solid accent hue cleanly.
    /// </summary>
    public static class XcThemePresets
    {
        private static XcPalette BuildSolidTheme(string id, string name, string accentHex, string accentBrightHex) =>
            new XcPalette(
                id: id,
                name: name,
                canvas: XcPalette.Hex("#0B0D12F2"),
                surface: XcPalette.Hex("#12151EF5"),
                surfaceElevated: XcPalette.Hex("#191D28FF"),
                controlBg: XcPalette.Hex("#212634F5"),
                controlHover: XcPalette.Hex("#2C3346FF"),
                controlPressed: XcPalette.Hex("#171B26FF"),
                border: XcPalette.Hex("#FFFFFF1E"),
                borderHighlight: XcPalette.Hex("#FFFFFF52"),
                accentPrimary: XcPalette.Hex(accentHex),
                accentSecondary: XcPalette.Hex(accentBrightHex),
                textPrimary: XcPalette.Hex("#F5F7FAFF"),
                textSecondary: XcPalette.Hex("#B8C0CEFF"),
                textMuted: XcPalette.Hex("#7D8698FF"),
                success: XcPalette.Hex("#28C77BFF"),
                warning: XcPalette.Hex("#EAB338FF"),
                danger: XcPalette.Hex("#E54858FF"),
                info: XcPalette.Hex("#38BDF8FF"),
                overlayDim: XcPalette.Hex("#05070BF6"));

        /// <summary>Default Beat Saber Blue: blends seamlessly with Beat Saber's own UI and SongCore.</summary>
        public static XcPalette BeatSaberBlue { get; } =
            BuildSolidTheme("bs-blue", "Beat Saber Blue", "#0099F5FF", "#38C0FFFF");

        /// <summary>Clean Steel Cyan accent on neutral dark graphite.</summary>
        public static XcPalette SteelCyan { get; } =
            BuildSolidTheme("steel-cyan", "Steel Cyan", "#00B4CCFF", "#3AD8EBFF");

        /// <summary>Beat Saber Saber-Red accent on neutral dark graphite.</summary>
        public static XcPalette SaberRed { get; } =
            BuildSolidTheme("saber-red", "Saber Red", "#E0384EFF", "#FF6678FF");

        /// <summary>Calm Emerald accent on neutral dark graphite.</summary>
        public static XcPalette Emerald { get; } =
            BuildSolidTheme("emerald", "Emerald", "#1FB878FF", "#4AD99BFF");

        /// <summary>Minimalist neutral monochrome white/silver accent.</summary>
        public static XcPalette Graphite { get; } =
            BuildSolidTheme("graphite", "Graphite", "#6E7B91FF", "#D8E0ECFF");

        /// <summary>All built-in theme presets in display order.</summary>
        public static IReadOnlyList<XcPalette> All { get; } = new[]
        {
            BeatSaberBlue,
            SteelCyan,
            SaberRed,
            Emerald,
            Graphite,
        };

        /// <summary>Finds a theme by id or display name, falling back to <see cref="BeatSaberBlue"/>.</summary>
        public static XcPalette Find(string? idOrName)
        {
            if (string.IsNullOrWhiteSpace(idOrName))
            {
                return BeatSaberBlue;
            }

            foreach (XcPalette preset in All)
            {
                if (string.Equals(preset.Id, idOrName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(preset.Name, idOrName, StringComparison.OrdinalIgnoreCase))
                {
                    return preset;
                }
            }

            return BeatSaberBlue;
        }
    }

    /// <summary>
    /// Global active theme coordinator for XC.UI. Switching themes refreshes all mounted elements live.
    /// </summary>
    public static class XcThemeManager
    {
        private static XcPalette _current = XcThemePresets.BeatSaberBlue;

        /// <summary>Currently active XC.UI palette.</summary>
        public static XcPalette Current => _current;

        /// <summary>Raised whenever the active theme changes.</summary>
        public static event Action<XcPalette>? ThemeChanged;

        /// <summary>Switches the active theme and refreshes all mounted XC.UI elements live.</summary>
        public static void SetTheme(XcPalette palette)
        {
            if (palette == null || ReferenceEquals(_current, palette))
            {
                return;
            }

            _current = palette;
            ThemeChanged?.Invoke(_current);
        }

        /// <summary>Switches the active theme by preset id or display name.</summary>
        public static void SetTheme(string idOrName) => SetTheme(XcThemePresets.Find(idOrName));
    }
}
