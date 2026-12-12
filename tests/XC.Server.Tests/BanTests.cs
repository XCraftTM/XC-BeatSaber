#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using Xunit;

namespace XC.Server.Tests
{
    public sealed class BanTests
    {
        [Fact]
        public void Host_CanBanPlayer_AndBannedPlayerCannotRejoinSameRoom()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(3);

            f.Send(1, new BanPlayerPacket { PlayerId = 3 });

            ErrorPacket banNotice = Assert.Single(f.Sink.To<ErrorPacket>(3));
            Assert.Equal(ErrorCode.Banned, banNotice.Code);
            Assert.False(banNotice.IsFatal);
            Assert.Contains("banned", banNotice.Message);

            PlayerLeftPacket left = f.Sink.LastTo<PlayerLeftPacket>(2);
            Assert.Equal(3, left.PlayerId);
            Assert.Equal(PlayerLeftReason.Banned, left.Reason);

            // Rejoining the same room with the same session is rejected.
            int roomStatesBefore = f.Sink.To<RoomStatePacket>(3).Count();
            f.Send(3, new JoinRoomPacket { RoomCode = code });
            ErrorPacket rejoinErr = f.Sink.LastTo<ErrorPacket>(3);
            Assert.Equal(ErrorCode.Banned, rejoinErr.Code);
            Assert.False(rejoinErr.IsFatal);
            Assert.Equal(roomStatesBefore, f.Sink.To<RoomStatePacket>(3).Count());

            // Reconnecting on a new session with the same UserId is still blocked for this room.
            f.Connect(4, name: "NewName", userId: "user3");
            f.Send(4, new JoinRoomPacket { RoomCode = code });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(4));
            Assert.Empty(f.Sink.To<RoomStatePacket>(4));

            // Bans are per-lobby: the banned player can still join a different room.
            var otherRoom = f.Hub.CreateRoom()!;
            f.Send(4, new JoinRoomPacket { RoomCode = otherRoom.Code });
            Assert.Single(f.Sink.To<RoomStatePacket>(4));
        }

        [Fact]
        public void NonHost_CannotBanPlayer()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);

            f.Send(2, new BanPlayerPacket { PlayerId = 1 });

            Assert.Equal(new[] { ErrorCode.NotHost }, f.ErrorsTo(2));
            Assert.Empty(f.Sink.To<PlayerLeftPacket>(1));
        }

        [Fact]
        public void Host_CannotBanSelfOrUnknownPlayer()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);

            f.Send(1, new BanPlayerPacket { PlayerId = 1 });
            f.Send(1, new BanPlayerPacket { PlayerId = 999 });

            Assert.Equal(new[] { ErrorCode.PlayerNotFound, ErrorCode.PlayerNotFound }, f.ErrorsTo(1));
        }

        [Fact]
        public void Ban_ByRemoteIp_BlocksSameIp_WithoutBanningGenericQuestUserId()
        {
            var f = new HubFixture();
            var room = f.Hub.CreateRoom()!;
            f.Connect(1, name: "Host", userId: "host-uid", remoteIp: "198.51.100.1");
            f.Send(1, new JoinRoomPacket { RoomCode = room.Code, HostKey = room.HostKey });

            f.Connect(2, name: "QuestTroll", userId: "quest-player", remoteIp: "203.0.113.42");
            f.Send(2, new JoinRoomPacket { RoomCode = room.Code });

            f.Send(1, new BanPlayerPacket { PlayerId = 2 });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(2));

            // Another Quest player from a different IP with the same generic "quest-player" fallback CAN join.
            f.Connect(3, name: "OtherQuest", userId: "quest-player", remoteIp: "198.51.100.7");
            f.Send(3, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Single(f.Sink.To<RoomStatePacket>(3));
            Assert.Empty(f.ErrorsTo(3));

            // Reconnect from the banned IP (including IPv4-mapped IPv6 and a different name/userId) is blocked.
            f.Connect(4, name: "Disguised", userId: "different-uid", remoteIp: "::ffff:203.0.113.42");
            f.Send(4, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(4));
            Assert.Empty(f.Sink.To<RoomStatePacket>(4));
        }

        [Fact]
        public void Ban_LoopbackIp_DoesNotBanOtherLocalClients()
        {
            var f = new HubFixture();
            var room = f.Hub.CreateRoom()!;
            f.Connect(1, name: "Host", userId: "local-host", remoteIp: "127.0.0.1");
            f.Send(1, new JoinRoomPacket { RoomCode = room.Code, HostKey = room.HostKey });

            f.Connect(2, name: "Bot1", userId: "local-bot-1", remoteIp: "::ffff:127.0.0.1");
            f.Send(2, new JoinRoomPacket { RoomCode = room.Code });

            f.Send(1, new BanPlayerPacket { PlayerId = 2 });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(2));

            // Banned bot cannot rejoin (matched by unique UserId).
            f.Connect(3, name: "Bot1Again", userId: "local-bot-1", remoteIp: "::1");
            f.Send(3, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(3));

            // Another local client on loopback with a distinct UserId CAN join freely.
            f.Connect(4, name: "Bot2", userId: "local-bot-2", remoteIp: "127.0.0.1");
            f.Send(4, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Single(f.Sink.To<RoomStatePacket>(4));
            Assert.Empty(f.ErrorsTo(4));
        }

        [Fact]
        public void Ban_FallbackName_OnlyAppliesWithoutUniqueUserIdOrRealIp()
        {
            var f = new HubFixture();
            var room = f.Hub.CreateRoom()!;
            f.Connect(1, name: "Host", userId: "host-1", remoteIp: "127.0.0.1");
            f.Send(1, new JoinRoomPacket { RoomCode = room.Code, HostKey = room.HostKey });

            f.Connect(2, name: "LocalQuest", userId: "quest-player", remoteIp: "127.0.0.1");
            f.Send(2, new JoinRoomPacket { RoomCode = room.Code });

            f.Send(1, new BanPlayerPacket { PlayerId = 2 });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(2));

            // Same fallback name without unique UserId or real IP is rejected (case-insensitive).
            f.Connect(3, name: "localquest", userId: "quest-player", remoteIp: "localhost");
            f.Send(3, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(3));

            // A player with a real unique UserId is not blocked by the fallback name entry.
            f.Connect(4, name: "LocalQuest", userId: "real-steam-user", remoteIp: "127.0.0.1");
            f.Send(4, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Single(f.Sink.To<RoomStatePacket>(4));
            Assert.Empty(f.ErrorsTo(4));
        }

        [Fact]
        public void Ban_PersistsAcrossReroll_AndFinishesRoundWhenLastParticipantBanned()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.SelectDemoLevel();
            f.MakeReady(1, 2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });
            f.Send(1, new LevelFinishedPacket { Result = new PlayerResult { EndReason = LevelEndReason.Cleared, Score = 500 } });

            // Banning the last still-playing member ends the round cleanly.
            f.Send(1, new BanPlayerPacket { PlayerId = 2 });
            Assert.Equal(PlayerLeftReason.Banned, f.Sink.LastTo<PlayerLeftPacket>(1).Reason);
            ResultsPacket results = f.Sink.LastTo<ResultsPacket>(1);
            Assert.Equal(LevelEndReason.DidNotFinish, results.Results.Single(r => r.PlayerId == 2).EndReason);

            // Rerolling the room code does not clear the room's ban list.
            f.Send(1, new RerollCodePacket());
            string newCode = f.Sink.LastTo<RoomCodeChangedPacket>(1).RoomCode;
            f.Send(2, new JoinRoomPacket { RoomCode = newCode });
            Assert.Equal(ErrorCode.Banned, f.ErrorsTo(2).Last());
            Assert.Single(f.Sink.To<RoomStatePacket>(2));
        }

        [Fact]
        public void Ban_SharedNatIp_BlocksGuestWithoutLockingOutHostOrThirdPlayer()
        {
            var f = new HubFixture();
            var room = f.Hub.CreateRoom()!;
            const string sharedNatIp = "203.0.113.42";

            f.Connect(1, name: "Host", userId: "host-uid", remoteIp: sharedNatIp);
            f.Send(1, new JoinRoomPacket { RoomCode = room.Code, HostKey = room.HostKey });

            f.Connect(2, name: "Guest", userId: "guest-uid", remoteIp: sharedNatIp);
            f.Send(2, new JoinRoomPacket { RoomCode = room.Code });

            f.Send(1, new BanPlayerPacket { PlayerId = 2 });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(2));

            // Banned guest cannot rejoin from the same NAT IP (matched by unique UserId).
            f.Connect(3, name: "GuestRenamed", userId: "guest-uid", remoteIp: sharedNatIp);
            f.Send(3, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(3));
            Assert.Empty(f.Sink.To<RoomStatePacket>(3));

            // Host disconnects and reconnects cleanly from the exact same NAT IP.
            f.Hub.OnDisconnected(1);
            f.Connect(4, name: "Host", userId: "host-uid", remoteIp: sharedNatIp);
            f.Send(4, new JoinRoomPacket { RoomCode = room.Code, HostKey = room.HostKey });
            Assert.Single(f.Sink.To<RoomStatePacket>(4));
            Assert.Empty(f.ErrorsTo(4));

            // A 3rd player behind the same NAT router with a distinct UserId can still join cleanly.
            f.Connect(5, name: "ThirdPlayer", userId: "third-uid", remoteIp: sharedNatIp);
            f.Send(5, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Single(f.Sink.To<RoomStatePacket>(5));
            Assert.Empty(f.ErrorsTo(5));
        }

        [Fact]
        public void Ban_SharedNatIp_GenericQuestUserId_BlocksByFallbackName_AndHostKeyBypassesIpBan()
        {
            var f = new HubFixture();
            var room = f.Hub.CreateRoom()!;
            const string sharedNatIp = "203.0.113.55";

            f.Connect(1, name: "Host", userId: "host-uid", remoteIp: sharedNatIp);
            f.Send(1, new JoinRoomPacket { RoomCode = room.Code, HostKey = room.HostKey });

            f.Connect(2, name: "QuestGuest", userId: "quest-player", remoteIp: sharedNatIp);
            f.Send(2, new JoinRoomPacket { RoomCode = room.Code });

            // Shared NAT IP is NOT added to _bannedIps; generic-UserId guest falls back to name ban.
            f.Send(1, new BanPlayerPacket { PlayerId = 2 });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(2));

            // Same generic Quest guest cannot rejoin even from a real IP (fallback name blocks it).
            f.Connect(3, name: "questguest", userId: "quest-player", remoteIp: sharedNatIp);
            f.Send(3, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(3));
            Assert.Empty(f.Sink.To<RoomStatePacket>(3));

            // Another Quest player on the same shared NAT IP with a different name CAN still join.
            f.Connect(4, name: "QuestFriend", userId: "quest-player", remoteIp: sharedNatIp);
            f.Send(4, new JoinRoomPacket { RoomCode = room.Code });
            Assert.Single(f.Sink.To<RoomStatePacket>(4));
            Assert.Empty(f.ErrorsTo(4));

            // Even if a distinct IP WAS IP-banned (not shared at ban time), a host presenting HostKey bypasses IP bans.
            f.Connect(5, name: "RemoteTroll", userId: "troll-uid", remoteIp: "198.51.100.99");
            f.Send(5, new JoinRoomPacket { RoomCode = room.Code });
            f.Send(1, new BanPlayerPacket { PlayerId = 5 });
            Assert.Equal(new[] { ErrorCode.Banned }, f.ErrorsTo(5));

            f.Hub.OnDisconnected(1);
            f.Connect(6, name: "HostOnSameIp", userId: "host-uid", remoteIp: "198.51.100.99");
            f.Send(6, new JoinRoomPacket { RoomCode = room.Code, HostKey = room.HostKey });
            Assert.Single(f.Sink.To<RoomStatePacket>(6));
            Assert.Empty(f.ErrorsTo(6));
        }

        [Fact]
        public void QuickPlay_DoesNotAllowNonHostBan()
        {
            var f = new HubFixture();
            string code = f.Hub.FindQuickPlayRoom(DifficultyMask.All)!;
            f.Connect(1);
            f.Connect(2);
            f.Send(1, new JoinRoomPacket { RoomCode = code });
            f.Send(2, new JoinRoomPacket { RoomCode = code });

            f.Send(1, new BanPlayerPacket { PlayerId = 2 });
            Assert.Equal(new[] { ErrorCode.NotHost }, f.ErrorsTo(1));
        }
    }
}
