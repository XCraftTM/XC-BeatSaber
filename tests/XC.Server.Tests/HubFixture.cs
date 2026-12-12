#nullable enable
using System.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Lobby;
using XC.Server.Configuration;
using XC.Server.Hub;

namespace XC.Server.Tests
{
    /// <summary>
    /// A hub with fake clock and sink plus helpers to drive typical flows.
    /// Player ids equal session ids, so tests use small ints like 1, 2, 3.
    /// </summary>
    internal sealed class HubFixture
    {
        public HubFixture(XcServerOptions? options = null)
        {
            // Most tests check the round itself; they start at once (no map wait, no
            // lobby countdown). StartSequenceTests pass their own options.
            Options = options ?? new XcServerOptions { MapWaitSec = 0, StartCountdownSec = 0 };
            Hub = new ServerHub(Microsoft.Extensions.Options.Options.Create(Options), Clock, Sink, NullLoggerFactory.Instance);
        }

        public XcServerOptions Options { get; }

        public FakeClock Clock { get; } = new FakeClock();

        public RecordingSink Sink { get; } = new RecordingSink();

        public ServerHub Hub { get; }

        public void Connect(int sessionId, string name = "", string? userId = null, string remoteIp = "")
        {
            Hub.OnConnected(sessionId, remoteIp);
            Hub.OnPacket(sessionId, new HelloPacket
            {
                ProtocolVersion = ProtocolInfo.ProtocolVersion,
                UserId = userId ?? ("user" + sessionId),
                UserName = name.Length > 0 ? name : "P" + sessionId,
                Platform = Platform.Steam,
            });
        }

        /// <summary>
        /// Advances the fake clock by <paramref name="totalMs"/> while sending periodic pings
        /// for <paramref name="activeSessionIds"/> so active clients stay alive past the
        /// 20 s heartbeat timeout, then runs <see cref="ServerHub.Tick"/>.
        /// </summary>
        public void AdvanceWithHeartbeats(long totalMs, params int[] activeSessionIds)
        {
            const long stepMs = 5_000;
            long remaining = totalMs;
            while (remaining > 0)
            {
                long step = remaining > stepMs ? stepMs : remaining;
                Clock.Advance(step);
                foreach (int id in activeSessionIds)
                {
                    Send(id, new PingPacket { ClientTimeMs = Clock.NowMs });
                }

                remaining -= step;
            }

            Hub.Tick();
        }

        public void Send(int sessionId, IXcPacket packet) => Hub.OnPacket(sessionId, packet);

        /// <summary>Creates a room, connects players 1..count, player 1 joins with the host key.</summary>
        public string CreateRoomWithPlayers(int count)
        {
            CreatedRoom room = Hub.CreateRoom()!;
            for (int id = 1; id <= count; id++)
            {
                Connect(id);
                Send(id, new JoinRoomPacket { RoomCode = room.Code, HostKey = id == 1 ? room.HostKey : string.Empty });
            }

            return room.Code;
        }

        public void SelectDemoLevel(int hostId = 1) => Send(hostId, new SelectLevelPacket { Selection = DemoSelection() });

        public void MakeReady(params int[] ids)
        {
            foreach (int id in ids)
            {
                Send(id, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            }
        }

        public ErrorCode[] ErrorsTo(int sessionId) => Sink.To<ErrorPacket>(sessionId).Select(e => e.Code).ToArray();

        public static LevelSelection DemoSelection() => new LevelSelection
        {
            Level = new LevelRef { LevelId = "custom_level_ABC", Characteristic = "Standard", Difficulty = Difficulty.Hard },
            SongName = "Demo",
        };
    }
}
