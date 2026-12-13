#nullable enable
using System;

namespace XC.Voice.Audio
{
    /// <summary>+6 dB for one voice at unity volume, with headroom for simultaneous speakers.</summary>
    internal static class VoicePlayback
    {
        public static float Boost(int active) => 2f / (float)Math.Sqrt(Math.Max(1, active));

        public static float Limit(float sample)
        {
            if (sample > 0.8f) return 0.8f + 0.2f * (float)Math.Tanh((sample - 0.8f) * 5f);
            if (sample < -0.8f) return -0.8f + 0.2f * (float)Math.Tanh((sample + 0.8f) * 5f);
            return sample;
        }
    }

    /// <summary>Recent mono playback, written and searched on the main thread at 48 kHz.</summary>
    internal sealed class PlaybackReference
    {
        private const int Frame = VoiceAudioFormat.FrameSamples;
        private const int Capacity = 16 * Frame;
        private readonly float[] _samples = new float[Capacity + Frame];
        private int _next;
        private int _count;

        public void Add(float[] samples, float gain)
        {
            for (int i = 0; i < Frame; i++)
            {
                _samples[_next + i] = samples[i] * gain;
            }

            // Mirror the first frame so even a window crossing the wrap is contiguous.
            if (_next == 0)
            {
                Array.Copy(_samples, 0, _samples, Capacity, Frame);
            }

            _next = (_next + Frame) % Capacity;
            _count = Math.Min(Capacity, _count + Frame);
        }

        /// <summary>Find the speaker delay, then remove only audio correlated with playback.</summary>
        public void Suppress(float[] mic)
        {
            if (_count < Frame) return;
            float best = 0f;
            int offset = 0;
            // Speech is band limited. Search at 8 kHz, then refine at full sample rate.
            for (int lag = 0; lag <= _count - Frame; lag += 6)
            {
                int start = (_next + Capacity - Frame - lag) % Capacity;
                float cross = 0f;
                float energy = 0f;
                for (int i = 0; i < Frame; i += 12)
                {
                    float sample = _samples[start + i];
                    cross += mic[i] * sample;
                    energy += sample * sample;
                }

                float score = cross * cross / (energy + 0.00001f);
                if (score > best)
                {
                    best = score;
                    offset = lag;
                }
            }

            best = 0f;
            float scale = 0f;
            int match = 0;
            float power = 0f;
            for (int i = 0; i < Frame; i++) power += mic[i] * mic[i];
            for (int lag = Math.Max(0, offset - 5); lag <= Math.Min(_count - Frame, offset + 5); lag++)
            {
                int start = (_next + Capacity - Frame - lag) % Capacity;
                float cross = 0f;
                float energy = 0f;
                for (int i = 0; i < Frame; i++)
                {
                    float sample = _samples[start + i];
                    cross += mic[i] * sample;
                    energy += sample * sample;
                }

                float score = cross * cross / ((energy + 0.0001f) * (power + 0.0001f));
                if (score > best)
                {
                    best = score;
                    match = start;
                    scale = Math.Max(-1.5f, Math.Min(1.5f, cross / (energy + 0.0001f)));
                }
            }

            // Squared normalized correlation. Preserve double-talk at low confidence.
            if (best < 0.36f) return;
            float residual = best > 0.85f ? 0.3f : 1f;
            for (int i = 0; i < Frame; i++) mic[i] = (mic[i] - scale * _samples[match + i]) * residual;
        }
    }

    /// <summary>High-pass filter and adaptive three-band noise suppression before gain and VAD.</summary>
    internal sealed class VoiceCleanup
    {
        private const int Frame = VoiceAudioFormat.FrameSamples;
        private readonly float[] _low = new float[Frame];
        private readonly float[] _high = new float[Frame];
        private readonly float[] _floor = { 0.001f, 0.001f, 0.001f };
        private readonly float[] _gain = { 1f, 1f, 1f };
        private float _dc;
        private float _bass;
        private float _speech;

        public void Process(float[] mic, PlaybackReference? playback)
        {
            playback?.Suppress(mic);
            for (int i = 0; i < Frame; i++)
            {
                // One-pole crossovers at approximately 90, 350 and 4000 Hz.
                _dc += 0.0117f * (mic[i] - _dc);
                float clean = mic[i] - _dc;
                _bass += 0.0448f * (clean - _bass);
                _speech += 0.408f * (clean - _speech);
                _low[i] = _bass;
                mic[i] = _speech - _bass;
                _high[i] = clean - _speech;
            }

            Reduce(_low, 0);
            Reduce(mic, 1);
            Reduce(_high, 2);
            for (int i = 0; i < Frame; i++) mic[i] += _low[i] + _high[i];
        }

        private void Reduce(float[] band, int index)
        {
            float sum = 0f;
            for (int i = 0; i < Frame; i++) sum += band[i] * band[i];
            float rms = (float)Math.Sqrt(sum / Frame);
            // Follow quiet frames quickly. Bound upward tracking so continuous speech survives.
            float floor = _floor[index];
            floor += (rms < floor ? 0.18f : 0.025f) * (Math.Min(0.012f, rms) - floor);
            _floor[index] = Math.Max(0.0003f, floor);
            float target = Math.Max(0.12f, Math.Min(1f, (rms / _floor[index] - 1.15f) * 0.65f));
            float gain = _gain[index];
            float end = gain + (target > gain ? 1f : 0.35f) * (target - gain);
            float step = (end - gain) / Frame;
            for (int i = 0; i < Frame; i++)
            {
                gain += step;
                band[i] *= gain;
            }
            _gain[index] = end;
        }
    }
}
