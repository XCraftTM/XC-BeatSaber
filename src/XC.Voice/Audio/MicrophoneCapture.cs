#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace XC.Voice.Audio
{
    /// <summary>
    /// Captures microphone audio via <see cref="Microphone"/>, converts it to 48 kHz mono
    /// 20 ms frames (960 samples), and applies gain + RMS voice activity detection (VAD).
    /// Main-thread only.
    /// </summary>
    internal sealed class MicrophoneCapture : IDisposable
    {
        public const string SystemDefaultLabel = "System default";
        private const int ClipLengthSec = 1;
        private const int VadHoldFrames = 13; // ~260 ms hold so word endings are not clipped
        private const int MaxFramesPerTick = 8;

        // Unity 6 (Beat Saber 1.44.1) added an AudioClip.GetData(Span<float>, int) overload referencing
        // netstandard 2.1's Span<T>. Bind the classic (float[], int) overload once so net472 builds cleanly
        // against both Unity 2022.3 (1.40.8) and Unity 6 (1.44.1) with zero per-frame reflection overhead.
        private static readonly Func<AudioClip, float[], int, bool> GetAudioClipData = CreateGetDataDelegate();

        private static Func<AudioClip, float[], int, bool> CreateGetDataDelegate()
        {
            var method = typeof(AudioClip).GetMethod(
                "GetData",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance,
                null,
                new[] { typeof(float[]), typeof(int) },
                null) ?? throw new MissingMethodException(nameof(AudioClip), "GetData(float[], int)");
            return (Func<AudioClip, float[], int, bool>)Delegate.CreateDelegate(
                typeof(Func<AudioClip, float[], int, bool>),
                method);
        }

        private readonly List<float> _accumulator = new List<float>(VoiceAudioFormat.FrameSamples * 4);
        private readonly float[] _frameOut = new float[VoiceAudioFormat.FrameSamples];
        private float[] _rawScratch = Array.Empty<float>();

        private VoiceCleanup _cleanup = new VoiceCleanup();
        private AudioClip? _clip;
        private string? _activeDevice;
        private int _lastSamplePos;
        private int _holdRemaining;
        private double _resamplePhase;

        public bool IsCapturing => _clip != null;

        public bool IsSpeaking { get; private set; }

        public float LastRms { get; private set; }

        public string? LastError { get; private set; }

        /// <summary>Returns the selectable microphone list ("System default" followed by OS devices).</summary>
        public static List<string> GetAvailableDevices()
        {
            var result = new List<string> { SystemDefaultLabel };
            string[]? devices = Microphone.devices;
            if (devices != null)
            {
                for (int i = 0; i < devices.Length; i++)
                {
                    if (!string.IsNullOrEmpty(devices[i]))
                    {
                        result.Add(devices[i]);
                    }
                }
            }

            return result;
        }

        /// <summary>Starts capturing from <paramref name="deviceName"/> (null/empty = system default).</summary>
        public bool StartCapture(string? deviceName)
        {
            StopCapture();
            LastError = null;

            string? normalized = string.IsNullOrWhiteSpace(deviceName) || string.Equals(deviceName, SystemDefaultLabel, StringComparison.Ordinal)
                ? null
                : deviceName;

            string[]? devices = Microphone.devices;
            if (devices == null || devices.Length == 0)
            {
                LastError = "No microphone detected.";
                return false;
            }

            if (normalized != null && Array.IndexOf(devices, normalized) < 0)
            {
                normalized = null;
            }

            try
            {
                _clip = Microphone.Start(normalized, loop: true, lengthSec: ClipLengthSec, frequency: VoiceAudioFormat.SampleRate);
                if (_clip == null)
                {
                    LastError = "Could not open microphone.";
                    return false;
                }

                _activeDevice = normalized;
                _cleanup = new VoiceCleanup();
                _lastSamplePos = 0;
                _holdRemaining = 0;
                _resamplePhase = 0;
                _accumulator.Clear();
                IsSpeaking = false;
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"Microphone error: {ex.Message}";
                StopCapture();
                return false;
            }
        }

        /// <summary>Stops microphone capture immediately and releases the temporary AudioClip.</summary>
        public void StopCapture()
        {
            if (_clip != null)
            {
                try
                {
                    if (Microphone.IsRecording(_activeDevice))
                    {
                        Microphone.End(_activeDevice);
                    }
                }
                catch
                {
                    // Ignore Unity shutdown / device unplug errors.
                }

                UnityEngine.Object.Destroy(_clip);
                _clip = null;
            }

            _activeDevice = null;
            _lastSamplePos = 0;
            _holdRemaining = 0;
            _accumulator.Clear();
            IsSpeaking = false;
            LastRms = 0f;
        }

        /// <summary>
        /// Reads newly recorded samples from Unity, slices 20 ms frames, runs gain + VAD,
        /// and invokes <paramref name="onVoiceFrame"/> for each active voice frame.
        /// </summary>
        public void ReadFrames(Action<float[]> onVoiceFrame, float micGain, float vadThreshold, bool isMuted, bool cleanup, PlaybackReference? playback)
        {
            AudioClip? clip = _clip;
            if (clip == null)
            {
                IsSpeaking = false;
                return;
            }

            int currentPos = Microphone.GetPosition(_activeDevice);
            if (currentPos < 0 || currentPos == _lastSamplePos)
            {
                return;
            }

            int totalSamples = clip.samples;
            int available = currentPos >= _lastSamplePos
                ? currentPos - _lastSamplePos
                : (totalSamples - _lastSamplePos) + currentPos;

            if (available <= 0 || available > totalSamples)
            {
                _lastSamplePos = currentPos;
                return;
            }

            int channels = Math.Max(1, clip.channels);
            int neededFloats = available * channels;
            if (_rawScratch.Length < neededFloats)
            {
                _rawScratch = new float[neededFloats];
            }

            // Read wrapped ring buffer in one or two contiguous chunks.
            int firstChunk = Math.Min(available, totalSamples - _lastSamplePos);
            if (firstChunk > 0)
            {
                GetAudioClipData(clip, _rawScratch, _lastSamplePos);
                AppendMonoResampled(_rawScratch, firstChunk, channels, clip.frequency);
            }

            int remaining = available - firstChunk;
            if (remaining > 0)
            {
                GetAudioClipData(clip, _rawScratch, 0);
                AppendMonoResampled(_rawScratch, remaining, channels, clip.frequency);
            }

            _lastSamplePos = currentPos;

            // Keep backlog bounded if main thread hitched (e.g. during scene load).
            int maxBuffered = VoiceAudioFormat.FrameSamples * MaxFramesPerTick;
            if (_accumulator.Count > maxBuffered)
            {
                _accumulator.RemoveRange(0, _accumulator.Count - maxBuffered);
            }

            int emitted = 0;
            while (_accumulator.Count >= VoiceAudioFormat.FrameSamples && emitted < MaxFramesPerTick)
            {
                _accumulator.CopyTo(0, _frameOut, 0, VoiceAudioFormat.FrameSamples);
                if (cleanup && !isMuted)
                {
                    _cleanup.Process(_frameOut, playback);
                }

                double sumSq = 0;
                for (int i = 0; i < VoiceAudioFormat.FrameSamples; i++)
                {
                    float sample = _frameOut[i] * micGain;
                    if (sample > 1f)
                    {
                        sample = 1f;
                    }
                    else if (sample < -1f)
                    {
                        sample = -1f;
                    }

                    _frameOut[i] = sample;
                    sumSq += sample * sample;
                }

                _accumulator.RemoveRange(0, VoiceAudioFormat.FrameSamples);
                emitted++;

                float rms = (float)Math.Sqrt(sumSq / VoiceAudioFormat.FrameSamples);
                LastRms = rms;

                if (isMuted)
                {
                    _holdRemaining = 0;
                    IsSpeaking = false;
                    continue;
                }

                if (vadThreshold <= 0f || rms >= vadThreshold)
                {
                    _holdRemaining = VadHoldFrames;
                    IsSpeaking = true;
                }
                else if (_holdRemaining > 0)
                {
                    _holdRemaining--;
                    IsSpeaking = true;
                }
                else
                {
                    IsSpeaking = false;
                }

                if (IsSpeaking)
                {
                    onVoiceFrame(_frameOut);
                }
            }
        }

        public void Dispose() => StopCapture();

        private void AppendMonoResampled(float[] interleaved, int sampleFrames, int channels, int inputRate)
        {
            if (sampleFrames <= 0)
            {
                return;
            }

            if (inputRate == VoiceAudioFormat.SampleRate)
            {
                if (channels == 1)
                {
                    for (int i = 0; i < sampleFrames; i++)
                    {
                        _accumulator.Add(interleaved[i]);
                    }
                }
                else
                {
                    float invChannels = 1f / channels;
                    for (int i = 0; i < sampleFrames; i++)
                    {
                        float sum = 0f;
                        int baseIdx = i * channels;
                        for (int ch = 0; ch < channels; ch++)
                        {
                            sum += interleaved[baseIdx + ch];
                        }

                        _accumulator.Add(sum * invChannels);
                    }
                }

                return;
            }

            // Linear resample when the OS microphone does not run at 48 kHz.
            double step = (double)inputRate / VoiceAudioFormat.SampleRate;
            float invCh = 1f / channels;
            while (_resamplePhase < sampleFrames - 1)
            {
                int idx0 = (int)_resamplePhase;
                int idx1 = idx0 + 1;
                float frac = (float)(_resamplePhase - idx0);
                float s0 = SampleMono(interleaved, idx0, channels, invCh);
                float s1 = SampleMono(interleaved, idx1, channels, invCh);
                _accumulator.Add(s0 + (s1 - s0) * frac);
                _resamplePhase += step;
            }

            _resamplePhase -= sampleFrames;
            if (_resamplePhase < 0)
            {
                _resamplePhase = 0;
            }
        }

        private static float SampleMono(float[] interleaved, int frameIndex, int channels, float invChannels)
        {
            if (channels == 1)
            {
                return interleaved[frameIndex];
            }

            float sum = 0f;
            int baseIdx = frameIndex * channels;
            for (int ch = 0; ch < channels; ch++)
            {
                sum += interleaved[baseIdx + ch];
            }

            return sum * invChannels;
        }
    }
}
