#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace XC.Protocol.Time
{
    /// <summary>
    /// Estimates the offset between a client's local clock and the server clock
    /// from Ping/Pong samples (NTP-like).
    /// </summary>
    /// <remarks>
    /// For one sample: offset = serverTime − (clientSend + clientReceive) / 2.
    /// This assumes symmetric latency. Samples with a high round-trip time are the
    /// least reliable (queueing, resends), so only the fastest half of the recent
    /// samples is used and the median of their offsets is taken. The median makes
    /// single outliers harmless.
    /// Pure logic without I/O so it can be unit tested and shared by the game
    /// client and XC.FakeClient.
    /// </remarks>
    public sealed class ClockSyncEstimator
    {
        /// <summary>How many recent samples are kept.</summary>
        public const int DefaultWindowSize = 16;

        /// <summary>Samples needed before <see cref="IsSynchronized"/> becomes true.</summary>
        public const int MinSamplesForSync = 5;

        private readonly int _windowSize;
        private readonly Queue<ClockSample> _samples = new Queue<ClockSample>();

        /// <summary>Creates an estimator keeping the last <paramref name="windowSize"/> samples.</summary>
        public ClockSyncEstimator(int windowSize = DefaultWindowSize)
        {
            if (windowSize < MinSamplesForSync)
            {
                throw new ArgumentOutOfRangeException(nameof(windowSize));
            }

            _windowSize = windowSize;
        }

        /// <summary>Number of samples currently in the window.</summary>
        public int SampleCount => _samples.Count;

        /// <summary>True once enough samples exist for a stable estimate.</summary>
        public bool IsSynchronized => _samples.Count >= MinSamplesForSync;

        /// <summary>Current estimate: serverTimeMs = localTimeMs + OffsetMs.</summary>
        public long OffsetMs { get; private set; }

        /// <summary>Median round-trip time of the samples used for the estimate.</summary>
        public long RoundTripMs { get; private set; }

        /// <summary>
        /// Spread (max − min) of the offsets used for the estimate. A small value means a
        /// stable sync; PLAN.md Phase 2 targets less than ~10 ms.
        /// </summary>
        public long SpreadMs { get; private set; }

        /// <summary>Adds one Ping/Pong measurement and updates the estimate.</summary>
        /// <param name="clientSendMs">Local time when the Ping was sent.</param>
        /// <param name="serverTimeMs">Server time written into the Pong.</param>
        /// <param name="clientReceiveMs">Local time when the Pong arrived.</param>
        /// <returns>False if the sample was rejected (negative round trip).</returns>
        public bool AddSample(long clientSendMs, long serverTimeMs, long clientReceiveMs)
        {
            long roundTripMs = clientReceiveMs - clientSendMs;
            if (roundTripMs < 0)
            {
                return false;
            }

            long offsetMs = serverTimeMs - (clientSendMs + roundTripMs / 2);
            _samples.Enqueue(new ClockSample(offsetMs, roundTripMs));
            while (_samples.Count > _windowSize)
            {
                _samples.Dequeue();
            }

            Recalculate();
            return true;
        }

        /// <summary>Converts a local time to server time using the current estimate.</summary>
        public long ToServerTimeMs(long localTimeMs) => localTimeMs + OffsetMs;

        /// <summary>Converts a server time to local time using the current estimate.</summary>
        public long ToLocalTimeMs(long serverTimeMs) => serverTimeMs - OffsetMs;

        /// <summary>Forgets all samples (e.g. after reconnecting).</summary>
        public void Reset()
        {
            _samples.Clear();
            OffsetMs = 0;
            RoundTripMs = 0;
            SpreadMs = 0;
        }

        private void Recalculate()
        {
            // Keep at least one sample, otherwise the fastest half of the window.
            int keep = Math.Max(1, (_samples.Count + 1) / 2);
            List<ClockSample> fastest = _samples.OrderBy(s => s.RoundTripMs).Take(keep).ToList();

            List<long> offsets = fastest.Select(s => s.OffsetMs).OrderBy(o => o).ToList();
            OffsetMs = offsets[offsets.Count / 2];
            RoundTripMs = fastest[fastest.Count / 2].RoundTripMs;
            SpreadMs = offsets[offsets.Count - 1] - offsets[0];
        }

        private readonly struct ClockSample
        {
            public ClockSample(long offsetMs, long roundTripMs)
            {
                OffsetMs = offsetMs;
                RoundTripMs = roundTripMs;
            }

            public long OffsetMs { get; }

            public long RoundTripMs { get; }
        }
    }
}
