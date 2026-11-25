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
        /// <summary>Current monotonic time in milliseconds (arbitrary origin).</summary>
        public static long NowMs => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
    }
}
