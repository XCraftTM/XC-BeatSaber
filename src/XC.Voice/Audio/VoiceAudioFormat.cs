#nullable enable
using XC.Protocol.Packets.Voice;

namespace XC.Voice.Audio
{
    /// <summary>Shared Opus audio constants used by PC client, Quest client, and FakeClient.</summary>
    internal static class VoiceAudioFormat
    {
        public const int SampleRate = 48000;
        public const int Channels = 1;
        public const int FrameDurationMs = 20;
        public const int FrameSamples = SampleRate * FrameDurationMs / 1000; // 960 samples
        public const int Bitrate = 24000;
        public const int ExpectedPacketLossPercent = 5;
        public const int EncoderComplexity = 5;
        public const int MaxEncodedFrameBytes = VoiceAudioPacket.MaxOpusFrameBytes;
    }
}
