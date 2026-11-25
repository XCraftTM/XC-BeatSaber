#nullable enable
using XC.Core.Time;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>Tests for the client's monotonic clock (shared code, see XC.Core/Time).</summary>
    public sealed class LocalClockTests
    {
        private const long NanosecondTicksPerSecond = 1_000_000_000;

        [Fact]
        public void LongUptimeWithNanosecondTicks_DoesNotOverflow()
        {
            // 200 days of uptime in nanoseconds: ticks * 1000 would exceed long.MaxValue.
            long ticks = 200L * 24 * 3600 * NanosecondTicksPerSecond;
            Assert.Equal(200L * 24 * 3600 * 1000, LocalClock.ToMilliseconds(ticks, NanosecondTicksPerSecond));
        }

        [Fact]
        public void SubSecondTicks_AreConverted()
        {
            Assert.Equal(1_500, LocalClock.ToMilliseconds(15_000_000, 10_000_000));
            Assert.Equal(0, LocalClock.ToMilliseconds(999_999, NanosecondTicksPerSecond));
        }

        [Fact]
        public void NowMs_IsNonNegativeAndMonotonic()
        {
            long first = LocalClock.NowMs;
            long second = LocalClock.NowMs;
            Assert.True(first >= 0);
            Assert.True(second >= first);
        }
    }
}
