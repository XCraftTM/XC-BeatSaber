#nullable enable
using System;
using Concentus;
using Concentus.Enums;

namespace XC.Voice.Audio
{
    /// <summary>
    /// Thin RFC-6716 Opus encoder/decoder wrapper built on pure-managed Concentus 2.2.3.
    /// Game- and Unity-free so it can also be linked into console tools (XC.FakeClient).
    /// </summary>
    internal sealed class OpusCodec : IDisposable
    {
        private readonly IOpusEncoder _encoder;
        private readonly IOpusDecoder _decoder;
        private readonly byte[] _encodeScratch = new byte[VoiceAudioFormat.MaxEncodedFrameBytes];

        public OpusCodec()
        {
            // Force pure-managed C# so we never depend on a native opus.dll on Windows/Mono.
            OpusCodecFactory.AttemptToUseNativeLibrary = false;

            _encoder = OpusCodecFactory.CreateEncoder(VoiceAudioFormat.SampleRate, VoiceAudioFormat.Channels, OpusApplication.OPUS_APPLICATION_VOIP);
            _encoder.Bitrate = VoiceAudioFormat.Bitrate;
            _encoder.UseVBR = true;
            _encoder.UseInbandFEC = true;
            _encoder.PacketLossPercent = VoiceAudioFormat.ExpectedPacketLossPercent;
            _encoder.SignalType = OpusSignal.OPUS_SIGNAL_VOICE;
            _encoder.Complexity = VoiceAudioFormat.EncoderComplexity;

            _decoder = OpusCodecFactory.CreateDecoder(VoiceAudioFormat.SampleRate, VoiceAudioFormat.Channels);
        }

        /// <summary>Encodes one 20 ms mono float PCM frame (960 samples) into a new Opus byte array.</summary>
        public byte[] Encode(float[] pcmFrame)
        {
            if (pcmFrame.Length < VoiceAudioFormat.FrameSamples)
            {
                throw new ArgumentException($"PCM frame must have at least {VoiceAudioFormat.FrameSamples} samples.", nameof(pcmFrame));
            }

            int encodedBytes = _encoder.Encode(
                pcmFrame.AsSpan(0, VoiceAudioFormat.FrameSamples),
                VoiceAudioFormat.FrameSamples,
                _encodeScratch.AsSpan(),
                _encodeScratch.Length);
            if (encodedBytes <= 0)
            {
                return Array.Empty<byte>();
            }

            var result = new byte[encodedBytes];
            Buffer.BlockCopy(_encodeScratch, 0, result, 0, encodedBytes);
            return result;
        }

        /// <summary>Decodes an Opus packet into <paramref name="outputPcm"/> (must hold at least 960 floats).</summary>
        public int Decode(byte[] opusFrame, float[] outputPcm, bool decodeFec = false)
        {
            if (opusFrame.Length == 0 || outputPcm.Length < VoiceAudioFormat.FrameSamples)
            {
                return 0;
            }

            return _decoder.Decode(
                opusFrame.AsSpan(),
                outputPcm.AsSpan(0, VoiceAudioFormat.FrameSamples),
                VoiceAudioFormat.FrameSamples,
                decodeFec);
        }

        /// <summary>Generates one 20 ms packet-loss-concealment (PLC) frame when a packet was dropped.</summary>
        public int DecodePlc(float[] outputPcm)
        {
            if (outputPcm.Length < VoiceAudioFormat.FrameSamples)
            {
                return 0;
            }

            return _decoder.Decode(
                ReadOnlySpan<byte>.Empty,
                outputPcm.AsSpan(0, VoiceAudioFormat.FrameSamples),
                VoiceAudioFormat.FrameSamples,
                decode_fec: false);
        }

        /// <summary>Resets decoder state (e.g. after a long silence gap).</summary>
        public void ResetDecoder() => _decoder.ResetState();

        public void Dispose()
        {
            _encoder.Dispose();
            _decoder.Dispose();
        }
    }
}
