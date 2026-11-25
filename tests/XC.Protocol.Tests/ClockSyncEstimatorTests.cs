#nullable enable
using System;
using XC.Protocol.Time;
using Xunit;

namespace XC.Protocol.Tests
{
    /// <summary>Tests for the NTP-like clock offset estimation.</summary>
    public sealed class ClockSyncEstimatorTests
    {
        [Fact]
        public void SymmetricLatency_GivesExactOffset()
        {
            var estimator = new ClockSyncEstimator();
            const long trueOffsetMs = 5_000;

            for (int i = 0; i < 10; i++)
            {
                long send = i * 100;
                long server = send + 20 + trueOffsetMs; // 20 ms each way
                estimator.AddSample(send, server, send + 40);
            }

            Assert.True(estimator.IsSynchronized);
            Assert.Equal(trueOffsetMs, estimator.OffsetMs);
            Assert.Equal(40, estimator.RoundTripMs);
            Assert.Equal(0, estimator.SpreadMs);
            Assert.Equal(trueOffsetMs + 10, estimator.ToServerTimeMs(10));
            Assert.Equal(10, estimator.ToLocalTimeMs(trueOffsetMs + 10));
        }

        [Fact]
        public void SlowOutliers_AreIgnored()
        {
            var estimator = new ClockSyncEstimator();
            const long trueOffsetMs = -2_000;

            for (int i = 0; i < 8; i++)
            {
                long send = i * 100;
                estimator.AddSample(send, send + 10 + trueOffsetMs, send + 20);
            }

            // Resent / queued pings: huge RTT with an asymmetric delay.
            for (int i = 0; i < 4; i++)
            {
                long send = 1_000 + i * 100;
                estimator.AddSample(send, send + 400 + trueOffsetMs, send + 450);
            }

            Assert.Equal(trueOffsetMs, estimator.OffsetMs);
            Assert.Equal(20, estimator.RoundTripMs);
        }

        [Fact]
        public void JitteredSamples_StayWithinTenMilliseconds()
        {
            var random = new Random(1234);
            var estimator = new ClockSyncEstimator();
            const long trueOffsetMs = 123_456;

            for (int i = 0; i < 50; i++)
            {
                long send = i * 250;
                int upMs = 15 + random.Next(0, 25);
                int downMs = 15 + random.Next(0, 25);
                estimator.AddSample(send, send + upMs + trueOffsetMs, send + upMs + downMs);
            }

            Assert.InRange(estimator.OffsetMs, trueOffsetMs - 10, trueOffsetMs + 10);
        }

        [Fact]
        public void NegativeRoundTrip_IsRejected()
        {
            var estimator = new ClockSyncEstimator();
            Assert.False(estimator.AddSample(100, 200, 50));
            Assert.Equal(0, estimator.SampleCount);
        }

        [Fact]
        public void NotSynchronized_UntilMinimumSamples()
        {
            var estimator = new ClockSyncEstimator();
            for (int i = 0; i < ClockSyncEstimator.MinSamplesForSync - 1; i++)
            {
                estimator.AddSample(i, i, i + 2);
            }

            Assert.False(estimator.IsSynchronized);
            estimator.AddSample(10, 10, 12);
            Assert.True(estimator.IsSynchronized);

            estimator.Reset();
            Assert.False(estimator.IsSynchronized);
            Assert.Equal(0, estimator.OffsetMs);
        }

        [Fact]
        public void Window_KeepsOnlyRecentSamples()
        {
            var estimator = new ClockSyncEstimator(windowSize: 8);
            for (int i = 0; i < 20; i++)
            {
                estimator.AddSample(i, i, i + 2);
            }

            Assert.Equal(8, estimator.SampleCount);
        }
    }
}
