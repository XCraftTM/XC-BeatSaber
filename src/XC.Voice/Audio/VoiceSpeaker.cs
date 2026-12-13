#nullable enable
using System;
using UnityEngine;

namespace XC.Voice.Audio
{
    /// <summary>
    /// Decodes Opus frames for one remote peer and plays them through a dedicated Unity
    /// <see cref="AudioSource"/> via <see cref="OnAudioFilterRead"/> with a small jitter buffer.
    /// </summary>
    internal sealed class VoiceSpeaker : MonoBehaviour
    {
        private const int BufferFrames = 12;     // 240 ms ring buffer capacity
        private const int PrebufferFrames = 3;   // 60 ms jitter prebuffer
        private const int MaxPlcFrames = 2;
        private const int TalkspurtResetGap = 15;
        private const float SpeakingHoldSec = 0.25f;

        private const int BufferCapacity = VoiceAudioFormat.FrameSamples * BufferFrames;
        private const int PrebufferSamples = VoiceAudioFormat.FrameSamples * PrebufferFrames;

        private readonly object _bufferLock = new object();
        private readonly float[] _ringBuffer = new float[BufferCapacity];
        private readonly float[] _decodeScratch = new float[VoiceAudioFormat.FrameSamples];
        private readonly OpusCodec _codec = new OpusCodec();

        private AudioSource? _source;
        private AudioClip? _silentClip;
        private int _readPos;
        private int _writePos;
        private int _bufferedCount;
        private bool _isPlayingBuffered;
        private double _resamplePos;
        private int _outputSampleRate = VoiceAudioFormat.SampleRate;

        private bool _hasSequence;
        private ushort _lastSequence;
        private volatile float _gain = 1f;
        private volatile float _boost = 2f;
        private volatile int _activeSpeakers = 1;

        public void SetMixSize(int count)
        {
            _activeSpeakers = Math.Max(1, count);
            _boost = VoicePlayback.Boost(count);
        }
        public PlaybackReference Reference { get; } = new PlaybackReference();
        public float ReferencePower { get; private set; }

        private float _lastActivityTime = -10f;

        /// <summary>Playback volume multiplier (MasterVolume * PerUserVolume).</summary>
        public float Gain
        {
            get => _gain;
            set => _gain = Math.Max(0f, Math.Min(2f, value));
        }

        /// <summary>True while this peer recently sent audio.</summary>
        public bool IsSpeaking => Time.unscaledTime - _lastActivityTime <= SpeakingHoldSec;

        /// <summary>Sets up the AudioSource and silent driver clip (called once right after AddComponent).</summary>
        public void InitializePlayback(float initialGain)
        {
            Gain = initialGain;
            _outputSampleRate = Math.Max(8000, AudioSettings.outputSampleRate);

            _source = gameObject.AddComponent<AudioSource>();
            _source.spatialBlend = 0f;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.volume = 1f;
            _source.priority = 64;
            _source.bypassEffects = true;
            _source.bypassListenerEffects = true;
            _source.bypassReverbZones = true;

            _silentClip = AudioClip.Create("XC.Voice.Driver", VoiceAudioFormat.SampleRate, 1, VoiceAudioFormat.SampleRate, stream: false);
            _source.clip = _silentClip;
            _source.Play();
        }

        /// <summary>Decodes one incoming Opus frame (main thread) and appends PCM to the jitter buffer.</summary>
        public void EnqueuePacket(ushort sequence, byte[] opusFrame)
        {
            if (opusFrame.Length == 0)
            {
                return;
            }

            if (_hasSequence)
            {
                ushort delta = (ushort)(sequence - _lastSequence);
                if (delta == 0 || delta > 32768)
                {
                    // Duplicate or out-of-order late packet: drop.
                    return;
                }

                if (delta > TalkspurtResetGap)
                {
                    _codec.ResetDecoder();
                }
                else if (delta > 1)
                {
                    int missed = Math.Min(delta - 1, MaxPlcFrames);
                    for (int i = 0; i < missed; i++)
                    {
                        int plcSamples = _codec.DecodePlc(_decodeScratch);
                        if (plcSamples > 0)
                        {
                            WriteSamples(_decodeScratch, plcSamples);
                        }
                    }
                }
            }

            _hasSequence = true;
            _lastSequence = sequence;

            int decoded;
            try
            {
                decoded = _codec.Decode(opusFrame, _decodeScratch);
            }
            catch
            {
                return;
            }

            if (decoded > 0)
            {
                if (decoded == VoiceAudioFormat.FrameSamples)
                {
                    Reference.Add(_decodeScratch, Gain * _boost);
                    float energy = 0f;
                    for (int i = 0; i < decoded; i++) energy += _decodeScratch[i] * _decodeScratch[i];
                    ReferencePower = energy * Gain * Gain;
                }

                WriteSamples(_decodeScratch, decoded);
                _lastActivityTime = Time.unscaledTime;
            }
        }

        private void WriteSamples(float[] pcm, int count)
        {
            lock (_bufferLock)
            {
                // Drop oldest samples if buffer overflows (keeps latency bounded).
                int overflow = (_bufferedCount + count) - BufferCapacity;
                if (overflow > 0)
                {
                    int drop = Math.Min(overflow, _bufferedCount);
                    _readPos = (_readPos + drop) % BufferCapacity;
                    _bufferedCount -= drop;
                }

                for (int i = 0; i < count; i++)
                {
                    _ringBuffer[_writePos] = pcm[i];
                    _writePos = (_writePos + 1) % BufferCapacity;
                }

                _bufferedCount += count;
            }
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (channels <= 0 || data.Length == 0)
            {
                return;
            }

            // Unity mixes separate AudioSources. Reserve peak headroom before summation.
            int active = _activeSpeakers;
            float gain = _gain * _boost;
            int outFrames = data.Length / channels;
            double ratio = (double)VoiceAudioFormat.SampleRate / _outputSampleRate;

            lock (_bufferLock)
            {
                if (!_isPlayingBuffered)
                {
                    if (_bufferedCount < PrebufferSamples)
                    {
                        Array.Clear(data, 0, data.Length);
                        return;
                    }

                    _isPlayingBuffered = true;
                    _resamplePos = 0;
                }

                if (_outputSampleRate == VoiceAudioFormat.SampleRate)
                {
                    for (int f = 0; f < outFrames; f++)
                    {
                        float sample = 0f;
                        if (_bufferedCount > 0)
                        {
                            sample = _ringBuffer[_readPos] * gain;
                            _readPos = (_readPos + 1) % BufferCapacity;
                            _bufferedCount--;
                        }
                        else
                        {
                            _isPlayingBuffered = false;
                        }

                        sample = VoicePlayback.Limit(sample * active) / active;
                        int baseIdx = f * channels;
                        for (int ch = 0; ch < channels; ch++)
                        {
                            data[baseIdx + ch] = sample;
                        }
                    }

                    return;
                }

                // Linear resampling when Unity output mixer is not 48 kHz (e.g. 44.1 kHz).
                for (int f = 0; f < outFrames; f++)
                {
                    float sample = 0f;
                    if (_bufferedCount >= 2)
                    {
                        int whole = (int)_resamplePos;
                        if (whole > 0)
                        {
                            int advance = Math.Min(whole, _bufferedCount - 1);
                            _readPos = (_readPos + advance) % BufferCapacity;
                            _bufferedCount -= advance;
                            _resamplePos -= advance;
                        }

                        float frac = (float)_resamplePos;
                        float s0 = _ringBuffer[_readPos];
                        float s1 = _ringBuffer[(_readPos + 1) % BufferCapacity];
                        sample = (s0 + (s1 - s0) * frac) * gain;
                        _resamplePos += ratio;
                    }
                    else if (_bufferedCount == 1)
                    {
                        sample = _ringBuffer[_readPos] * gain;
                        _readPos = (_readPos + 1) % BufferCapacity;
                        _bufferedCount = 0;
                        _isPlayingBuffered = false;
                    }
                    else
                    {
                        _isPlayingBuffered = false;
                    }

                    sample = VoicePlayback.Limit(sample * active) / active;
                    int baseIdx = f * channels;
                    for (int ch = 0; ch < channels; ch++)
                    {
                        data[baseIdx + ch] = sample;
                    }
                }
            }
        }

        private void OnDestroy()
        {
            if (_source != null)
            {
                _source.Stop();
                _source.clip = null;
            }

            if (_silentClip != null)
            {
                Destroy(_silentClip);
                _silentClip = null;
            }

            _codec.Dispose();
        }
    }
}
