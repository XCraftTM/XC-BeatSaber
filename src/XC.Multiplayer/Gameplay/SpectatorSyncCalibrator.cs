#nullable enable
using System;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Dynamically calibrates the spectator's local song clock against the watched player's actual
    /// cut packets so notes, audio, and delayed avatar swings stay tightly aligned despite latency
    /// jitter or clock drift.
    /// </summary>
    internal sealed class SpectatorSyncCalibrator
    {
        /// <summary>Smoothing weight for the very first cut sample so initial lock-in is quick.</summary>
        public const float FirstSampleAlpha = 0.6f;

        /// <summary>Steady-state EMA smoothing weight for subsequent cut samples.</summary>
        public const float SteadyAlpha = 0.25f;

        /// <summary>Samples whose error exceeds this threshold (seconds) are discarded as outliers.</summary>
        public const float MaxOutlierSec = 2.0f;

        /// <summary>Maximum absolute clock bias applied (seconds).</summary>
        public const float MaxBiasSec = 1.5f;

        /// <summary>
        /// Current estimated local-song-time bias (seconds): positive means the unadjusted spectator
        /// song clock runs ahead of the watched player's cuts and should be pulled back by this amount.
        /// </summary>
        public float BiasSec { get; private set; }

        /// <summary>True once at least one valid cut sample has been incorporated since the last reset.</summary>
        public bool HasSamples { get; private set; }

        /// <summary>
        /// Incorporates a <c>GoodCut</c>/<c>BadCut</c> arrival for the watched player.
        /// Returns true if the sample was accepted; false if rejected as an outlier or invalid input.
        /// </summary>
        public bool RecordCut(float noteTimeSec, float unadjustedLocalSongTimeSec, float currentLocalSongTimeSec, float replayDelaySec, float timeScale)
        {
            if (float.IsNaN(noteTimeSec) || float.IsNaN(unadjustedLocalSongTimeSec) || float.IsNaN(currentLocalSongTimeSec) || timeScale <= 0f)
            {
                return false;
            }

            float expectedLocalAtArrival = noteTimeSec - replayDelaySec * timeScale;
            float cutError = currentLocalSongTimeSec - expectedLocalAtArrival;
            float measuredBias = unadjustedLocalSongTimeSec - expectedLocalAtArrival;
            if (Math.Abs(cutError) > MaxOutlierSec || Math.Abs(measuredBias) > MaxOutlierSec)
            {
                return false;
            }

            float alpha = HasSamples ? SteadyAlpha : FirstSampleAlpha;
            float next = HasSamples ? BiasSec + alpha * (measuredBias - BiasSec) : alpha * measuredBias;
            BiasSec = Math.Max(-MaxBiasSec, Math.Min(MaxBiasSec, next));
            HasSamples = true;
            return true;
        }

        /// <summary>Resets calibration state (e.g. when switching to another spectated player).</summary>
        public void Reset()
        {
            BiasSec = 0f;
            HasSamples = false;
        }
    }
}
