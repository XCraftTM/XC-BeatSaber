#nullable enable
using System;
using System.Globalization;

namespace XC.UI.Math
{
    /// <summary>
    /// Pure deterministic UI math and formatting helpers (no Unity dependencies so every formula
    /// is covered by offline unit tests in <c>XC.UI.Tests</c>).
    /// </summary>
    public static class XcUiMath
    {
        /// <summary>Clamps <paramref name="value"/> to <c>[min, max]</c>.</summary>
        public static float Clamp(float value, float min, float max) =>
            value < min ? min : (value > max ? max : value);

        /// <summary>Clamps <paramref name="value"/> to <c>[0, 1]</c>.</summary>
        public static float Clamp01(float value) => Clamp(value, 0f, 1f);

        /// <summary>
        /// Snaps a slider value to the nearest valid step starting from <paramref name="min"/>,
        /// clamped cleanly to <c>[min, max]</c>.
        /// </summary>
        public static float SnapSliderValue(float value, float min, float max, float step, bool integerOnly = false)
        {
            if (max <= min)
            {
                return min;
            }

            float clamped = Clamp(value, min, max);
            if (step > 1e-6f)
            {
                float steps = (float)System.Math.Round((clamped - min) / step, MidpointRounding.AwayFromZero);
                clamped = Clamp(min + steps * step, min, max);
            }

            if (integerOnly)
            {
                clamped = Clamp((float)System.Math.Round(clamped, MidpointRounding.AwayFromZero), min, max);
            }

            return clamped;
        }

        /// <summary>Converts a value in <c>[min, max]</c> to normalized <c>[0, 1]</c>.</summary>
        public static float ValueToNormalized(float value, float min, float max)
        {
            if (max <= min)
            {
                return 0f;
            }

            return Clamp01((value - min) / (max - min));
        }

        /// <summary>Converts a normalized <c>[0, 1]</c> position to a snapped value in <c>[min, max]</c>.</summary>
        public static float NormalizedToValue(float normalized, float min, float max, float step, bool integerOnly = false)
        {
            float raw = min + Clamp01(normalized) * (max - min);
            return SnapSliderValue(raw, min, max, step, integerOnly);
        }

        /// <summary>
        /// Steps an index by <paramref name="delta"/> inside <c>[0, count - 1]</c>, optionally wrapping around.
        /// </summary>
        public static int StepIndex(int current, int delta, int count, bool wrap = true)
        {
            if (count <= 0)
            {
                return 0;
            }

            int next = current + delta;
            if (wrap)
            {
                next %= count;
                if (next < 0)
                {
                    next += count;
                }

                return next;
            }

            return next < 0 ? 0 : (next >= count ? count - 1 : next);
        }

        /// <summary>
        /// Parses an RGB or RGBA hex string (<c>#RRGGBB</c> or <c>#RRGGBBAA</c>) into normalized float channels.
        /// </summary>
        public static bool TryParseHexRgba(string? hex, out float r, out float g, out float b, out float a)
        {
            r = g = b = 1f;
            a = 1f;
            if (string.IsNullOrWhiteSpace(hex))
            {
                return false;
            }

            string s = hex!.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal))
            {
                s = s.Substring(1);
            }

            if (s.Length != 6 && s.Length != 8)
            {
                return false;
            }

            if (!byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte rb)
                || !byte.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte gb)
                || !byte.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte bb))
            {
                return false;
            }

            byte ab = 255;
            if (s.Length == 8
                && !byte.TryParse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ab))
            {
                return false;
            }

            r = rb / 255f;
            g = gb / 255f;
            b = bb / 255f;
            a = ab / 255f;
            return true;
        }

        /// <summary>
        /// Computes equal grid cell width so <paramref name="columns"/> cells fit cleanly inside
        /// <paramref name="totalWidth"/> with the given horizontal padding and inter-column spacing.
        /// </summary>
        public static float ComputeGridCellWidth(float totalWidth, int columns, float horizontalPadding, float spacing)
        {
            int cols = columns < 1 ? 1 : columns;
            float available = totalWidth - horizontalPadding * 2f - spacing * (cols - 1);
            return available > 1f ? available / cols : 1f;
        }

        /// <summary>Escapes TextMeshPro rich-text tags so user-supplied strings never inject markup.</summary>
        public static string EscapeRichText(string? input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            return input!.Replace("<", "<\u200B");
        }
    }
}
