#nullable enable
using System;
using Concentus.Enums;
using Concentus.Structs;

namespace XC.Voice.Audio
{
    /// <summary>
    /// Thin RFC-6716 Opus encoder/decoder wrapper built on pure-managed Concentus.
    /// Game- and Unity-free so it can also be linked into console tools (XC.FakeClient).
    /// </summary>
    internal sealed class OpusCodec
    {
        private readonly OpusEncoder _encoder;
        private readonly OpusDecoder _decoder;
        private readonly byte[] _encodeScratch = new byte[VoiceAudioFormat.MaxEncodedFrameBytes];

        public OpusCodec()
        {
            _encoder = OpusEncoder.Create(VoiceAudioFormat.SampleRate, VoiceAudioFormat.Channels, OpusApplication.OPUS_APPLICATION_VOIP);
            _encoder.Bitrate = VoiceAudioFormat.Bitrate;
            _encoder.UseVBR = true;
            _encoder.UseInbandFEC = true;
            _encoder.PacketLossPercent = VoiceAudioFormat.ExpectedPacketLossPercent;
            _encoder.SignalType = OpusSignal.OPUS_SIGNAL_VOICE;
            _encoder.Complexity = VoiceAudioFormat.EncoderComplexity;

            _decoder = OpusDecoder.Create(VoiceAudioFormat.SampleRate, VoiceAudioFormat.Channels);
        }

        /// <summary>Encodes one 20 ms mono float PCM frame (960 samples) into a new Opus byte array.</summary>
        public byte[] Encode(float[] pcmFrame)
        {
            if (pcmFrame.Length < VoiceAudioFormat.FrameSamples)
            {
                throw new ArgumentException($"PCM frame must have at least {VoiceAudioFormat.FrameSamples} samples.", nameof(pcmFrame));
            }

            int encodedBytes = _encoder.Encode(pcmFrame, 0, VoiceAudioFormat.FrameSamples, _encodeScratch, 0, _encodeScratch.Length);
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

            return _decoder.Decode(opusFrame, 0, opusFrame.Length, outputPcm, 0, VoiceAudioFormat.FrameSamples, decodeFec);
        }

        /// <summary>Generates one 20 ms packet-loss-concealment (PLC) frame when a packet was dropped.</summary>
        public int DecodePlc(float[] outputPcm)
        {
            if (outputPcm.Length < VoiceAudioFormat.FrameSamples)
            {
                return 0;
            }

            return _decoder.Decode((byte[]?)null, 0, 0, outputPcm, 0, VoiceAudioFormat.FrameSamples, decode_fec: false);
        }

        /// <summary>Resets decoder state (e.g. after a long silence gap).</summary>
        public void ResetDecoder() => _decoder.ResetState();
    }
}
