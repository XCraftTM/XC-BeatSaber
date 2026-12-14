#nullable enable
using XC.UI.Math;
using Xunit;

namespace XC.UI.Tests
{
    public sealed class XcUiMathTests
    {
        [Fact]
        public void SliderSnappingAndNormalizationRoundTripCleanly()
        {
            Assert.Equal(90f, XcUiMath.SnapSliderValue(89.6f, 60f, 120f, 2f, integerOnly: true));
            Assert.Equal(60f, XcUiMath.SnapSliderValue(10f, 60f, 120f, 2f, integerOnly: true));
            Assert.Equal(120f, XcUiMath.SnapSliderValue(200f, 60f, 120f, 2f, integerOnly: true));

            float norm = XcUiMath.ValueToNormalized(90f, 60f, 120f);
            Assert.Equal(0.5f, norm, 4);
            Assert.Equal(90f, XcUiMath.NormalizedToValue(norm, 60f, 120f, 2f, integerOnly: true));
        }

        [Fact]
        public void StepIndexWrapsAndClampsAsConfigured()
        {
            Assert.Equal(0, XcUiMath.StepIndex(3, 1, 4, wrap: true));
            Assert.Equal(3, XcUiMath.StepIndex(0, -1, 4, wrap: true));
            Assert.Equal(3, XcUiMath.StepIndex(3, 1, 4, wrap: false));
            Assert.Equal(0, XcUiMath.StepIndex(0, -1, 4, wrap: false));
        }

        [Fact]
        public void HexRgbaParsingHandlesSixAndEightDigitHex()
        {
            Assert.True(XcUiMath.TryParseHexRgba("#7C5CFF", out float r, out float g, out float b, out float a));
            Assert.InRange(r, 0.48f, 0.49f);
            Assert.InRange(g, 0.36f, 0.37f);
            Assert.Equal(1f, b, 3);
            Assert.Equal(1f, a, 3);

            Assert.True(XcUiMath.TryParseHexRgba("#00D4FF80", out _, out _, out _, out float halfA));
            Assert.InRange(halfA, 0.49f, 0.51f);

            Assert.False(XcUiMath.TryParseHexRgba("not-a-color", out _, out _, out _, out _));
        }

        [Fact]
        public void GridCellWidthAndRichTextEscapeBehaveSafely()
        {
            float cell = XcUiMath.ComputeGridCellWidth(100f, 3, horizontalPadding: 2f, spacing: 2f);
            Assert.Equal((100f - 4f - 4f) / 3f, cell, 4);

            Assert.Equal("<\u200Bcolor=#fff>Hi", XcUiMath.EscapeRichText("<color=#fff>Hi"));
            Assert.Equal(string.Empty, XcUiMath.EscapeRichText(null));
        }
    }
}
