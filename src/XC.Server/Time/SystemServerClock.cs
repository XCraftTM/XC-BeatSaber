#nullable enable
using System;
using System.Diagnostics;

namespace XC.Server.Time
{
    /// <summary>
    /// Server clock based on the Unix time at startup plus a monotonic stopwatch.
    /// </summary>
    /// <remarks>
    /// The wall clock may jump (NTP adjustments); a jump during a round would shift
    /// every start time. The stopwatch never jumps, so only the start offset comes
    /// from the wall clock.
    /// </remarks>
    public sealed class SystemServerClock : IServerClock
    {
        private readonly long _startUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

        /// <inheritdoc />
        public long NowMs => _startUnixMs + _stopwatch.ElapsedMilliseconds;
    }
}
