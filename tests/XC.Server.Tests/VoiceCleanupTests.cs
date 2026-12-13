using System;
using System.Linq;
using XC.Voice.Audio;
using Xunit;

namespace XC.Server.Tests;

public sealed class VoiceCleanupTests
{
    [Fact]
    public void PlaybackDoublesSingleVoiceAndReservesHeadroomForTheMixer()
    {
        Assert.Equal(0.2f, VoicePlayback.Limit(0.1f * VoicePlayback.Boost(1)));
        Assert.Equal(1f, VoicePlayback.Boost(4));
        for (int n = 1; n <= 16; ++n)
        {
            float peak = VoicePlayback.Limit(2 * VoicePlayback.Boost(n) * n) / n;
            Assert.InRange(n * peak, 0f, 1f);
            Assert.Equal(-peak, VoicePlayback.Limit(-2 * VoicePlayback.Boost(n) * n) / n);
        }
    }

    private const int Frame = VoiceAudioFormat.FrameSamples;

    private static double Rms(float[] samples) => Math.Sqrt(samples.Average(x => x * x));

    [Fact]
    public void DelayedEchoAcrossRingBoundaryIsSuppressedAndIndependentVoiceSurvives()
    {
        var random = new Random(17);
        var playback = new PlaybackReference();
        float smooth = 0;
        var samples = new float[24 * Frame];
        for (int i = 0; i < samples.Length; ++i)
        {
            samples[i] = smooth = 0.88f * smooth + 0.08f * (2 * random.NextSingle() - 1);
        }

        for (int i = 0; i < samples.Length; i += Frame)
        {
            playback.Add(samples[i..(i + Frame)], 1);
        }

        var mic = samples.Skip(16 * Frame - 213).Take(Frame).Select(x => 0.4f * x).ToArray();
        double echo = Rms(mic);
        Assert.True(echo > 0.01);
        var local = Enumerable.Range(0, Frame).Select(i => 0.15f * MathF.Sin(i * MathF.PI / 30)).ToArray();
        var mixed = mic.Zip(local, (a, b) => a + b).ToArray();
        playback.Suppress(mic);
        Assert.True(Rms(mic) < echo * 0.15);
        playback.Suppress(mixed);
        Assert.True(Rms(mixed.Zip(local, (a, b) => a - b).ToArray()) <= echo * 1.01);
    }

    [Fact]
    public void NoiseIsAttenuatedAndVoiceRecoversAfterQuietFrames()
    {
        var random = new Random(17);
        var cleanup = new VoiceCleanup();
        var mic = new float[Frame];
        for (int n = 0; n < 150; ++n)
        {
            for (int i = 0; i < Frame; i++) mic[i] = (2 * random.NextSingle() - 1) * 0.01f;
            cleanup.Process(mic, null);
        }

        Assert.True(Rms(mic) < 0.002);
        for (int n = 0; n < 2; ++n)
        {
            for (int i = 0; i < Frame; ++i) mic[i] = 0.15f * MathF.Sin(i * MathF.PI / 30);
            cleanup.Process(mic, null);
        }

        Assert.True(Rms(mic) > 0.09);
    }
}
