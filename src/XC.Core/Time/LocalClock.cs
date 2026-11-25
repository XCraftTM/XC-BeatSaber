#nullable enable
using System.Diagnostics;

namespace XC.Core.Time
{
    /// <summary>
    /// Monotonic local time in milliseconds, the base for clock sync.
    /// </summary>
    /// <remarks>
    /// Game-independent: also compiled into XC.FakeClient and XC.Server.Tests.
    /// Stopwatch never jumps (unlike DateTime.Now), which matters because a
    /// jump would shift the synchronized song start.
    /// </remarks>
    public static class LocalClock
    {
        private const long MillisecondsPerSecond = 1000;

        /// <summary>Current monotonic time in milliseconds (arbitrary origin, never negative).</summary>
        public static long NowMs => ToMilliseconds(Stopwatch.GetTimestamp(), Stopwatch.Frequency);

        /// <summary>
        /// Converts stopwatch ticks to milliseconds without overflow.
        /// </summary>
        /// <remarks>
        /// <c>ticks * 1000 / frequency</c> overflows on Linux, where ticks are
        /// nanoseconds since boot: after ~107 days of uptime the product exceeds
        /// long.MaxValue and the clock turns negative (seen on the homelab).
        /// </remarks>
        public static long ToMilliseconds(long ticks, long frequency) =>
            ticks / frequency * MillisecondsPerSecond + ticks % frequency * MillisecondsPerSecond / frequency;
    }
}
