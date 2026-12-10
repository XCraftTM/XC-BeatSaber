#nullable enable
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using XC.Core.Networking;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Voice;
using XC.Voice.Audio;

namespace XC.FakeClient
{
    /// <summary>
    /// Standalone voice bot for testing XC.Voice end-to-end without a second headset:
    /// joins a voice channel by lobby code, optionally streams a pulsed Opus test tone,
    /// and logs incoming Opus frames from real players.
    /// </summary>
    internal sealed class VoiceBot
    {
        private const float ToneAmplitude = 0.15f;
        private const int ToneOnFrames = 50;    // 1.0 s tone
        private const int ToneCycleFrames = 100; // 1.0 s silence (2.0 s cycle)

        public static async Task<int> RunAsync(FakeClientOptions options, CancellationToken token)
        {
            byte[] channelKey = VoiceChannelKey.FromLobbyCode(options.VoiceCode!);
            using var api = new ServerApi(options.HttpUrl);
            ServerApi.StatusDto status = await api.GetStatusAsync();
            string host = options.UdpHost ?? new Uri(options.HttpUrl).Host;
            int port = options.UdpPort ?? status.UdpPort;
            string name = options.NamePrefix + "Voice";

            Console.WriteLine($"VoiceBot '{name}' connecting to {host}:{port} (channel '{options.VoiceCode}', tone={options.VoiceTone}, {options.VoiceFreqHz} Hz)...");

            using var codec = new OpusCodec();
            var pcm = new float[VoiceAudioFormat.FrameSamples];
            var decodePcm = new float[VoiceAudioFormat.FrameSamples];
            bool joined = false;
            int receivedAudioPackets = 0;
            double phase = 0;
            ushort seq = 0;
            int frameCounter = 0;

            using var conn = new XcConnection(new ConsoleNetworkLog(name, options.Verbose));
            conn.Connected += () =>
            {
                Console.WriteLine($"[{name}] Connected as peer #{conn.PlayerId}. Joining voice channel...");
                conn.Send(new JoinVoiceChannelPacket
                {
                    ChannelKey = channelKey,
                    DisplayName = name,
                    IsMuted = !options.VoiceTone,
                });
            };
            conn.Disconnected += reason => Console.WriteLine($"[{name}] Disconnected: {reason?.Message ?? "closed"}");
            conn.PacketReceived += packet =>
            {
                switch (packet)
                {
                    case VoiceChannelStatePacket state:
                        joined = true;
                        Console.WriteLine($"[{name}] Joined voice channel with {state.Peers.Count} peer(s). Press Ctrl+C to stop.");
                        break;
                    case VoicePeerJoinedPacket p:
                        Console.WriteLine($"[{name}] Peer joined: #{p.Peer.PeerId} '{p.Peer.DisplayName}' (muted={p.Peer.IsMuted})");
                        break;
                    case VoicePeerLeftPacket p:
                        Console.WriteLine($"[{name}] Peer left: #{p.PeerId}");
                        break;
                    case VoiceMuteStatePacket m:
                        Console.WriteLine($"[{name}] Peer #{m.PeerId} muted={m.IsMuted}");
                        break;
                    case VoiceAudioPacket a:
                        receivedAudioPackets++;
                        int decoded = codec.Decode(a.OpusFrame, decodePcm);
                        if (receivedAudioPackets == 1 || receivedAudioPackets % 50 == 0)
                        {
                            double rms = ComputeRms(decodePcm, decoded);
                            Console.WriteLine($"[{name}] Received audio from #{a.SenderId} (seq={a.Sequence}, {a.OpusFrame.Length} B, rms={rms:F3}, total={receivedAudioPackets})");
                        }

                        break;
                    case ErrorPacket e:
                        Console.WriteLine($"[{name}] Server error {e.Code}: {e.Message}");
                        break;
                }
            };

            var hello = new HelloPacket
            {
                ProtocolVersion = ProtocolInfo.ProtocolVersion,
                ModVersion = "0.1.0-fake",
                UserId = "fake-voice-" + name,
                UserName = name,
                Platform = Platform.Unknown,
            };
            hello.Capabilities.Add("XC.Voice");
            conn.Connect(host, port, hello);

            var sw = Stopwatch.StartNew();
            long nextFrameMs = 0;
            double phaseStep = 2.0 * Math.PI * options.VoiceFreqHz / VoiceAudioFormat.SampleRate;

            while (!token.IsCancellationRequested && conn.State != ConnectionState.Disconnected)
            {
                conn.Poll();

                if (joined && options.VoiceTone && sw.ElapsedMilliseconds >= nextFrameMs)
                {
                    nextFrameMs = Math.Max(nextFrameMs + VoiceAudioFormat.FrameDurationMs, sw.ElapsedMilliseconds);
                    bool toneOn = (frameCounter % ToneCycleFrames) < ToneOnFrames;
                    frameCounter++;

                    if (toneOn)
                    {
                        for (int i = 0; i < pcm.Length; i++)
                        {
                            pcm[i] = (float)(Math.Sin(phase) * ToneAmplitude);
                            phase += phaseStep;
                            if (phase >= 2.0 * Math.PI)
                            {
                                phase -= 2.0 * Math.PI;
                            }
                        }

                        byte[] encoded = codec.Encode(pcm);
                        if (encoded.Length > 0)
                        {
                            conn.Send(new VoiceAudioPacket { Sequence = unchecked(++seq), OpusFrame = encoded });
                        }
                    }
                }

                try
                {
                    await Task.Delay(5, token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }

            if (conn.State == ConnectionState.Connected)
            {
                conn.Send(new LeaveVoiceChannelPacket());
                conn.Disconnect();
            }

            return 0;
        }

        private static double ComputeRms(float[] pcm, int count)
        {
            if (count <= 0)
            {
                return 0;
            }

            double sumSq = 0;
            for (int i = 0; i < count; i++)
            {
                sumSq += pcm[i] * pcm[i];
            }

            return Math.Sqrt(sumSq / count);
        }
    }
}
