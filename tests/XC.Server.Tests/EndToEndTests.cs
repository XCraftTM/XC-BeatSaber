#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using XC.Core.Networking;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Packets.Voice;
using XC.Server.Transport;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>
    /// Runs the real server (REST + UDP on free local ports) and talks to it with
    /// the real client code (<see cref="XcConnection"/>).
    /// </summary>
    public sealed class EndToEndTests : IAsyncLifetime
    {
        private WebApplication? _app;
        private HttpClient? _http;
        private int _udpPort;

        public async Task InitializeAsync()
        {
            _app = Program.Build(new[] { "--Urls=http://127.0.0.1:0", "--XcServer:UdpPort=0", "--Logging:LogLevel:Default=Warning",
                // Start at once (the lobby countdown is covered by StartSequenceTests).
                "--XcServer:StartCountdownSec=0", "--XcServer:MapWaitSec=0" });
            await _app.StartAsync();
            _udpPort = await _app.Services.GetRequiredService<UdpTransport>().Started;
            _http = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
        }

        public async Task DisposeAsync()
        {
            _http?.Dispose();
            if (_app != null)
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
            }
        }

        [Fact]
        public async Task Status_ReportsProtocolAndPort()
        {
            JsonElement status = await _http!.GetFromJsonAsync<JsonElement>("/status");
            Assert.Equal(ProtocolInfo.ProtocolVersion, status.GetProperty("protocolVersion").GetInt32());
            Assert.Equal(_udpPort, status.GetProperty("udpPort").GetInt32());
        }

        [Fact]
        public async Task UnknownRoom_Returns404()
        {
            HttpResponseMessage response = await _http!.GetAsync("/rooms/ZZZZZ");
            Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        }

        [Fact]
        public async Task TwoClients_JoinRoomAndSyncClock()
        {
            JsonElement created = await CreateRoomAsync();
            string code = created.GetProperty("code").GetString()!;

            using var host = new TestClient("Host");
            using var guest = new TestClient("Guest");
            await host.ConnectAsync(_udpPort);
            await guest.ConnectAsync(_udpPort);

            host.Connection.Send(new JoinRoomPacket { RoomCode = code, HostKey = created.GetProperty("hostKey").GetString()! });
            await host.WaitForAsync<RoomStatePacket>();
            guest.Connection.Send(new JoinRoomPacket { RoomCode = code });
            RoomStatePacket state = await guest.WaitForAsync<RoomStatePacket>();

            Assert.Equal(2, state.Players.Count);
            Assert.Equal(host.Connection.PlayerId, state.HostPlayerId);
            Assert.Equal(guest.Connection.PlayerId, (await host.WaitForAsync<PlayerJoinedPacket>()).Player.Info.PlayerId);

            await guest.WaitUntilAsync(() => guest.Connection.Clock.IsSynchronized);
            Assert.True(guest.Connection.Clock.SpreadMs < 10, $"Spread {guest.Connection.Clock.SpreadMs} ms");

            JsonElement summary = await _http!.GetFromJsonAsync<JsonElement>($"/rooms/{code}");
            Assert.Equal(2, summary.GetProperty("playerCount").GetInt32());
        }

        [Fact]
        public async Task LiveScores_TravelOverSequencedChannel()
        {
            JsonElement created = await CreateRoomAsync();
            string code = created.GetProperty("code").GetString()!;
            using var host = new TestClient("Host");
            using var guest = new TestClient("Guest");
            await host.ConnectAsync(_udpPort);
            await guest.ConnectAsync(_udpPort);
            host.Connection.Send(new JoinRoomPacket { RoomCode = code, HostKey = created.GetProperty("hostKey").GetString()! });
            await host.WaitForAsync<RoomStatePacket>();
            guest.Connection.Send(new JoinRoomPacket { RoomCode = code });
            await guest.WaitForAsync<RoomStatePacket>();

            host.Connection.Send(new SelectLevelPacket { Selection = HubFixture.DemoSelection() });
            await guest.WaitForAsync<SelectLevelPacket>();
            foreach (TestClient c in new[] { host, guest })
            {
                c.Connection.Send(new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            }

            await host.WaitUntilAsync(() => host.Received.OfType<PlayerStateChangedPacket>().Count(p => p.IsReady) >= 2);
            host.Connection.Send(new XC.Protocol.Packets.Gameplay.StartRequestPacket());
            await guest.WaitForAsync<XC.Protocol.Packets.Gameplay.LoadLevelPacket>();
            host.Connection.Send(new XC.Protocol.Packets.Gameplay.LevelLoadedPacket { Success = true });
            guest.Connection.Send(new XC.Protocol.Packets.Gameplay.LevelLoadedPacket { Success = true });
            await guest.WaitForAsync<XC.Protocol.Packets.Gameplay.LevelStartPacket>();

            for (int i = 0; i < 10; i++)
            {
                host.Connection.Send(new XC.Protocol.Packets.Gameplay.ScoreUpdatePacket { Score = new ScoreSnapshot { Score = 100 + i } });
                await Task.Delay(20);
            }

            var score = await guest.WaitForAsync<XC.Protocol.Packets.Gameplay.PlayerScorePacket>();
            Assert.Equal(host.Connection.PlayerId, score.PlayerId);
        }

        [Fact]
        public async Task WrongProtocol_IsReportedToClient()
        {
            using var client = new TestClient("Old");
            ErrorPacket? reason = null;
            client.Connection.Disconnected += r => reason = r;
            client.Connection.Connect("127.0.0.1", _udpPort, new HelloPacket { ProtocolVersion = 999, UserName = "Old" });

            await client.WaitUntilAsync(() => reason != null);
            Assert.Equal(ErrorCode.IncompatibleProtocol, reason!.Code);
        }

        [Fact]
        public async Task SharedMapEndpoints_AuthenticateTokenAndServeArchive()
        {
            const string hash = "0123456789ABCDEF0123456789ABCDEF01234567";
            using (var badPut = new ByteArrayContent(new byte[] { 1, 2, 3 }))
            {
                HttpResponseMessage rejected = await _http!.PutAsync($"/maps/{hash}?token=invalid", badPut);
                Assert.Equal(System.Net.HttpStatusCode.BadRequest, rejected.StatusCode);
            }

            JsonElement created = await CreateRoomAsync();
            string code = created.GetProperty("code").GetString()!;
            using var host = new TestClient("Host");
            using var guest = new TestClient("Guest");
            await host.ConnectAsync(_udpPort);
            await guest.ConnectAsync(_udpPort);

            host.Connection.Send(new JoinRoomPacket { RoomCode = code, HostKey = created.GetProperty("hostKey").GetString()! });
            await host.WaitForAsync<RoomStatePacket>();
            guest.Connection.Send(new JoinRoomPacket { RoomCode = code });
            await guest.WaitForAsync<RoomStatePacket>();

            LevelSelection selection = HubFixture.DemoSelection();
            selection.Level.LevelId = "custom_level_" + hash;
            host.Connection.Send(new SelectLevelPacket { Selection = selection });
            await guest.WaitForAsync<SelectLevelPacket>();
            host.Connection.Send(new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            await host.WaitUntilAsync(() => host.Received.OfType<PlayerStateChangedPacket>().Any(p => p.MapAvailability == MapAvailability.Ready));

            guest.Connection.Send(new RequestMapSharePacket { Hash = hash });
            UploadMapSharePacket ask = await host.WaitForAsync<UploadMapSharePacket>();

            byte[] payload = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x01, 0x02 };
            using (var content = new ByteArrayContent(payload))
            {
                HttpResponseMessage uploaded = await _http!.PutAsync($"/maps/{hash}?token={Uri.EscapeDataString(ask.Token)}", content);
                Assert.Equal(System.Net.HttpStatusCode.NoContent, uploaded.StatusCode);
            }

            MapShareStatusPacket ready = await guest.WaitForAsync<MapShareStatusPacket>();
            Assert.True(ready.Available);

            HttpResponseMessage downloaded = await _http!.GetAsync($"/maps/{hash}");
            Assert.Equal(System.Net.HttpStatusCode.OK, downloaded.StatusCode);
            Assert.Equal(payload, await downloaded.Content.ReadAsByteArrayAsync());
        }

        [Fact]
        public async Task StandaloneVoiceChannel_RelaysOpusFramesOverVoiceChannel()
        {
            using var alice = new TestClient("Alice");
            using var bob = new TestClient("Bob");
            await alice.ConnectAsync(_udpPort);
            await bob.ConnectAsync(_udpPort);

            byte[] channelKey = VoiceChannelKey.FromLobbyCode("e2e-voice-lobby");
            alice.Connection.Send(new JoinVoiceChannelPacket { ChannelKey = channelKey, DisplayName = "Alice" });
            await alice.WaitForAsync<VoiceChannelStatePacket>();

            bob.Connection.Send(new JoinVoiceChannelPacket { ChannelKey = channelKey, DisplayName = "Bob" });
            VoiceChannelStatePacket bobState = await bob.WaitForAsync<VoiceChannelStatePacket>();
            Assert.Equal(2, bobState.Peers.Count);
            await alice.WaitForAsync<VoicePeerJoinedPacket>();

            byte[] fakeOpus = new byte[] { 0xF8, 0x01, 0x02, 0x03, 0x04, 0x05 };
            for (ushort seq = 1; seq <= 5; seq++)
            {
                alice.Connection.Send(new VoiceAudioPacket { Sequence = seq, OpusFrame = fakeOpus });
                await Task.Delay(15);
            }

            VoiceAudioPacket received = await bob.WaitForAsync<VoiceAudioPacket>();
            Assert.Equal(alice.Connection.PlayerId, received.SenderId);
            Assert.Equal(fakeOpus, received.OpusFrame);
        }

        [Fact]
        public async Task BanPlayer_OverUdp_RemovesTargetBlocksRejoinAndKeepsLoopbackPeersAllowed()
        {
            JsonElement created = await CreateRoomAsync();
            string code = created.GetProperty("code").GetString()!;

            using var host = new TestClient("Host");
            using var troll = new TestClient("Troll");
            using var bystander = new TestClient("Bystander");
            await host.ConnectAsync(_udpPort);
            await troll.ConnectAsync(_udpPort);

            host.Connection.Send(new JoinRoomPacket { RoomCode = code, HostKey = created.GetProperty("hostKey").GetString()! });
            await host.WaitForAsync<RoomStatePacket>();
            troll.Connection.Send(new JoinRoomPacket { RoomCode = code });
            await troll.WaitForAsync<RoomStatePacket>();
            await host.WaitForAsync<PlayerJoinedPacket>();

            host.Connection.Send(new BanPlayerPacket { PlayerId = troll.Connection.PlayerId });
            ErrorPacket banErr = await troll.WaitForAsync<ErrorPacket>();
            Assert.Equal(ErrorCode.Banned, banErr.Code);
            Assert.False(banErr.IsFatal);

            PlayerLeftPacket left = await host.WaitForAsync<PlayerLeftPacket>();
            Assert.Equal(troll.Connection.PlayerId, left.PlayerId);
            Assert.Equal(PlayerLeftReason.Banned, left.Reason);

            // Banned player cannot rejoin over UDP.
            troll.Connection.Send(new JoinRoomPacket { RoomCode = code });
            await troll.WaitUntilAsync(() => troll.Received.OfType<ErrorPacket>().Count(e => e.Code == ErrorCode.Banned) >= 2);

            // Another client on 127.0.0.1 with a distinct UserId can still join (loopback not IP-banned).
            await bystander.ConnectAsync(_udpPort);
            bystander.Connection.Send(new JoinRoomPacket { RoomCode = code });
            RoomStatePacket state = await bystander.WaitForAsync<RoomStatePacket>();
            Assert.Equal(2, state.Players.Count);
        }

        private async Task<JsonElement> CreateRoomAsync()
        {
            HttpResponseMessage response = await _http!.PostAsync("/rooms", null);
            Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        /// <summary>Wraps an <see cref="XcConnection"/> and collects received packets.</summary>
        private sealed class TestClient : IDisposable
        {
            private const int TimeoutMs = 5000;
            private readonly List<IXcPacket> _received = new List<IXcPacket>();
            private readonly string _name;

            public TestClient(string name)
            {
                _name = name;
                Connection = new XcConnection(new NullLog());
                Connection.PacketReceived += p => _received.Add(p);
            }

            public XcConnection Connection { get; }

            public IReadOnlyList<IXcPacket> Received => _received;

            public async Task ConnectAsync(int port)
            {
                Connection.Connect("127.0.0.1", port, new HelloPacket
                {
                    ProtocolVersion = ProtocolInfo.ProtocolVersion,
                    UserId = "test-" + _name,
                    UserName = _name,
                });
                await WaitUntilAsync(() => Connection.State == ConnectionState.Connected);
            }

            public async Task<T> WaitForAsync<T>() where T : IXcPacket
            {
                await WaitUntilAsync(() => _received.OfType<T>().Any());
                return _received.OfType<T>().First();
            }

            public async Task WaitUntilAsync(Func<bool> condition)
            {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(TimeoutMs);
                while (!condition())
                {
                    Assert.True(DateTime.UtcNow < deadline, $"{_name}: timed out.");
                    Connection.Poll();
                    await Task.Delay(5);
                }
            }

            public void Dispose()
            {
                Connection.Disconnect();
                Connection.Dispose();
            }
        }

        private sealed class NullLog : IXcNetworkLog
        {
            public void Info(string message)
            {
            }

            public void Warn(string message)
            {
            }

            public void Debug(string message)
            {
            }
        }
    }
}
