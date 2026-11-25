#nullable enable
using System;

namespace XC.Server.Security
{
    /// <summary>
    /// Classic token bucket: allows <c>refillPerSecond</c> events on average and
    /// bursts up to <c>capacity</c>.
    /// </summary>
    internal sealed class TokenBucket
    {
        private readonly double _capacity;
        private readonly double _refillPerMs;
        private double _tokens;
        private long _lastRefillMs;

        public TokenBucket(int capacity, int refillPerSecond, long nowMs)
        {
            _capacity = Math.Max(1, capacity);
            _refillPerMs = Math.Max(1, refillPerSecond) / 1000.0;
            _tokens = _capacity;
            _lastRefillMs = nowMs;
        }

        /// <summary>Consumes one token; returns false if the bucket is empty.</summary>
        public bool TryTake(long nowMs)
        {
            long elapsedMs = Math.Max(0, nowMs - _lastRefillMs);
            _tokens = Math.Min(_capacity, _tokens + elapsedMs * _refillPerMs);
            _lastRefillMs = nowMs;

            if (_tokens < 1)
            {
                return false;
            }

            _tokens -= 1;
            return true;
        }
    }
}
