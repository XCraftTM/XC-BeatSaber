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
        /// <summary>Hero display heading (6.0).</summary>
        Hero,

        /// <summary>Section or modal title (4.8).</summary>
        Title,

        /// <summary>Card or group heading (3.9).</summary>
        Subtitle,

        /// <summary>Control or setting label (3.4).</summary>
        Label,

        /// <summary>Standard body copy (3.1).</summary>
        Body,

        /// <summary>Muted helper text / badges (2.6).</summary>
        Caption,
    }

    /// <summary>Corner rounding size for XC.UI cards and buttons.</summary>
    public enum XcRadius
    {
        /// <summary>Subtle rounding (compact buttons, inputs).</summary>
        Sm,

        /// <summary>Medium rounding (standard cards, rows).</summary>
        Md,

        /// <summary>Generous rounding (modals, hero cards).</summary>
        Lg,

        /// <summary>Full capsule/pill rounding (badges, tabs, toggles).</summary>
        Pill,
    }

    /// <summary>Semantic visual color tokens defining a complete XC.UI theme.</summary>
    public sealed class XcPalette
    {
        /// <summary>Unique preset identifier (e.g. <c>xc-neon</c>).</summary>
        public string Id { get; }

        /// <summary>Human-readable display name.</summary>
        public string Name { get; }

        /// <summary>Base backdrop card fill.</summary>
        public Color Canvas { get; }

        /// <summary>Primary card surface color.</summary>
        public Color Surface { get; }

        /// <summary>Elevated card / modal surface color.</summary>
        public Color SurfaceElevated { get; }

        /// <summary>Interactive surface resting color.</summary>
        public Color ControlBg { get; }

        /// <summary>Interactive surface hovered color.</summary>
        public Color ControlHover { get; }

        /// <summary>Interactive surface pressed color.</summary>
        public Color ControlPressed { get; }

        /// <summary>Subtle resting border color.</summary>
        public Color Border { get; }

        /// <summary>Highlighted / focused luminous border color.</summary>
        public Color BorderHighlight { get; }

        /// <summary>Primary XC brand accent color.</summary>
        public Color AccentPrimary { get; }

        /// <summary>Secondary XC brand accent color (gradient end).</summary>
        public Color AccentSecondary { get; }

        /// <summary>Primary crisp foreground text color.</summary>
        public Color TextPrimary { get; }

        /// <summary>Secondary subtitle/label text color.</summary>
        public Color TextSecondary { get; }

        /// <summary>Muted hint/disabled text color.</summary>
        public Color TextMuted { get; }

        /// <summary>Positive / Ready / Connected semantic color.</summary>
        public Color Success { get; }

        /// <summary>Warning / Pending / Host-accent semantic color.</summary>
        public Color Warning { get; }

        /// <summary>Destructive / Error / Ban semantic color.</summary>
        public Color Danger { get; }

        /// <summary>Informational semantic color.</summary>
        public Color Info { get; }

        /// <summary>Modal backdrop dim color.</summary>
        public Color OverlayDim { get; }

        /// <summary>Creates a complete theme palette.</summary>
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
            XcTextStyle.Hero => 5.8f,
            XcTextStyle.Title => 4.6f,
            XcTextStyle.Subtitle => 3.8f,
            XcTextStyle.Label => 3.35f,
            XcTextStyle.Body => 3.05f,
            XcTextStyle.Caption => 2.55f,
            _ => 3.2f,
        };
    }

    /// <summary>Built-in curated XC.UI brand themes.</summary>
    public static class XcThemePresets
    {
        /// <summary>Default distinctive XC brand theme: deep obsidian slate + electric violet-to-cyan neon accents.</summary>
        public static XcPalette XcNeon { get; } = new XcPalette(
            id: "xc-neon",
            name: "XC Neon",
            canvas: XcPalette.Hex("#0B0E1AF2"),
            surface: XcPalette.Hex("#13182CF5"),
            surfaceElevated: XcPalette.Hex("#1A223CFF"),
            controlBg: XcPalette.Hex("#1F2845E8"),
            controlHover: XcPalette.Hex("#2B3861F5"),
            controlPressed: XcPalette.Hex("#161D35FF"),
            border: XcPalette.Hex("#354572AA"),
            borderHighlight: XcPalette.Hex("#7C5CFFFF"),
            accentPrimary: XcPalette.Hex("#7C5CFFFF"),
            accentSecondary: XcPalette.Hex("#00D4FFFF"),
            textPrimary: XcPalette.Hex("#F4F7FFFF"),
            textSecondary: XcPalette.Hex("#B3C0DEFF"),
            textMuted: XcPalette.Hex("#7482A6FF"),
            success: XcPalette.Hex("#2EE6A6FF"),
            warning: XcPalette.Hex("#FFC857FF"),
            danger: XcPalette.Hex("#FF4D6DFF"),
            info: XcPalette.Hex("#38BDF8FF"),
            overlayDim: XcPalette.Hex("#04060CF6"));

        /// <summary>Deep carbon dark surfaces with pure cyber-cyan &amp; cobalt accents.</summary>
        public static XcPalette ObsidianCyan { get; } = new XcPalette(
            id: "obsidian-cyan",
            name: "Obsidian Cyan",
            canvas: XcPalette.Hex("#080D16F2"),
            surface: XcPalette.Hex("#0F1826F5"),
            surfaceElevated: XcPalette.Hex("#162336FF"),
            controlBg: XcPalette.Hex("#1A2B42E8"),
            controlHover: XcPalette.Hex("#233B5CF5"),
            controlPressed: XcPalette.Hex("#111D2EFF"),
            border: XcPalette.Hex("#25486EAA"),
            borderHighlight: XcPalette.Hex("#00E5FFFF"),
            accentPrimary: XcPalette.Hex("#00C2FFFF"),
            accentSecondary: XcPalette.Hex("#007CF0FF"),
            textPrimary: XcPalette.Hex("#F0FAFFFF"),
            textSecondary: XcPalette.Hex("#9EC0DCFF"),
            textMuted: XcPalette.Hex("#63829EFF"),
            success: XcPalette.Hex("#2EE6A6FF"),
            warning: XcPalette.Hex("#FFD166FF"),
            danger: XcPalette.Hex("#FF5470FF"),
            info: XcPalette.Hex("#38BDF8FF"),
            overlayDim: XcPalette.Hex("#03060BF6"));

        /// <summary>Dark charcoal with energetic crimson-to-amber accents.</summary>
        public static XcPalette CrimsonPulse { get; } = new XcPalette(
            id: "crimson-pulse",
            name: "Crimson Pulse",
            canvas: XcPalette.Hex("#130C12F2"),
            surface: XcPalette.Hex("#1D131CF5"),
            surfaceElevated: XcPalette.Hex("#291A27FF"),
            controlBg: XcPalette.Hex("#331F30E8"),
            controlHover: XcPalette.Hex("#472A43F5"),
            controlPressed: XcPalette.Hex("#21131FFF"),
            border: XcPalette.Hex("#663455AA"),
            borderHighlight: XcPalette.Hex("#FF3366FF"),
            accentPrimary: XcPalette.Hex("#FF2E63FF"),
            accentSecondary: XcPalette.Hex("#FF8A4CFF"),
            textPrimary: XcPalette.Hex("#FFF4F7FF"),
            textSecondary: XcPalette.Hex("#DFB4C4FF"),
            textMuted: XcPalette.Hex("#9A7082FF"),
            success: XcPalette.Hex("#34D399FF"),
            warning: XcPalette.Hex("#FBBF24FF"),
            danger: XcPalette.Hex("#FF4D6DFF"),
            info: XcPalette.Hex("#60A5FAFF"),
            overlayDim: XcPalette.Hex("#0B050AF6"));

        /// <summary>Deep emerald-slate surfaces with vibrant mint-to-teal glow.</summary>
        public static XcPalette EmeraldMatrix { get; } = new XcPalette(
            id: "emerald-matrix",
            name: "Emerald Matrix",
            canvas: XcPalette.Hex("#081310F2"),
            surface: XcPalette.Hex("#0F1F1BF5"),
            surfaceElevated: XcPalette.Hex("#162D27FF"),
            controlBg: XcPalette.Hex("#1A3830E8"),
            controlHover: XcPalette.Hex("#244E43F5"),
            controlPressed: XcPalette.Hex("#10241FFF"),
            border: XcPalette.Hex("#2B6353AA"),
            borderHighlight: XcPalette.Hex("#00E699FF"),
            accentPrimary: XcPalette.Hex("#00D98BFF"),
            accentSecondary: XcPalette.Hex("#00B8D4FF"),
            textPrimary: XcPalette.Hex("#EEFFF8FF"),
            textSecondary: XcPalette.Hex("#9ED6C3FF"),
            textMuted: XcPalette.Hex("#5F9483FF"),
            success: XcPalette.Hex("#34D399FF"),
            warning: XcPalette.Hex("#FACC15FF"),
            danger: XcPalette.Hex("#F87171FF"),
            info: XcPalette.Hex("#38BDF8FF"),
            overlayDim: XcPalette.Hex("#030A08F6"));

        /// <summary>Clean minimalist monochrome dark slate with cool frost highlights.</summary>
        public static XcPalette MidnightSlate { get; } = new XcPalette(
            id: "midnight-slate",
            name: "Midnight Slate",
            canvas: XcPalette.Hex("#0D0F14F2"),
            surface: XcPalette.Hex("#151821F5"),
            surfaceElevated: XcPalette.Hex("#1E222EFF"),
            controlBg: XcPalette.Hex("#252B3BE8"),
            controlHover: XcPalette.Hex("#333B50F5"),
            controlPressed: XcPalette.Hex("#191D29FF"),
            border: XcPalette.Hex("#47516BAA"),
            borderHighlight: XcPalette.Hex("#CBD5E1FF"),
            accentPrimary: XcPalette.Hex("#94A3B8FF"),
            accentSecondary: XcPalette.Hex("#E2E8F0FF"),
            textPrimary: XcPalette.Hex("#F8FAFCFF"),
            textSecondary: XcPalette.Hex("#CBD5E1FF"),
            textMuted: XcPalette.Hex("#7B879EFF"),
            success: XcPalette.Hex("#4ADE80FF"),
            warning: XcPalette.Hex("#FBBF24FF"),
            danger: XcPalette.Hex("#FB7185FF"),
            info: XcPalette.Hex("#7DD3FCFF"),
            overlayDim: XcPalette.Hex("#05060AF6"));

        /// <summary>All built-in theme presets in display order.</summary>
        public static IReadOnlyList<XcPalette> All { get; } = new[]
        {
            XcNeon,
            ObsidianCyan,
            CrimsonPulse,
            EmeraldMatrix,
            MidnightSlate,
        };

        /// <summary>Finds a theme by id or display name, falling back to <see cref="XcNeon"/>.</summary>
        public static XcPalette Find(string? idOrName)
        {
            if (string.IsNullOrWhiteSpace(idOrName))
            {
                return XcNeon;
            }

            foreach (XcPalette preset in All)
            {
                if (string.Equals(preset.Id, idOrName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(preset.Name, idOrName, StringComparison.OrdinalIgnoreCase))
                {
                    return preset;
                }
            }

            return XcNeon;
        }
    }

    /// <summary>
    /// Global active theme coordinator for XC.UI. Calling <see cref="SetTheme(XcPalette)"/> immediately
    /// refreshes every mounted <c>XcElement</c> across all screens.
    /// </summary>
    public static class XcThemeManager
    {
        private static XcPalette _current = XcThemePresets.XcNeon;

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
