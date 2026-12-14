#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Lobby;
using XC.Server.Configuration;
using Xunit;

namespace XC.Server.Tests
{
    public sealed class LobbyTests
    {
        [Fact]
        public void Joining_SendsSnapshotAndNotifiesOthers()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);

            RoomStatePacket state = f.Sink.LastTo<RoomStatePacket>(2);
            Assert.Equal(2, state.Players.Count);
            Assert.Equal(1, state.HostPlayerId);
            Assert.Equal(2, f.Sink.LastTo<PlayerJoinedPacket>(1).Player.Info.PlayerId);
            Assert.Empty(f.Sink.To<PlayerJoinedPacket>(2));
        }

        [Fact]
        public void RoomCode_IsCaseInsensitive()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(1);
            f.Connect(2);
            f.Send(2, new JoinRoomPacket { RoomCode = code.ToLowerInvariant() });

            Assert.Single(f.Sink.To<RoomStatePacket>(2));
        }

        [Fact]
        public void UnknownRoom_IsRejected()
        {
            var f = new HubFixture();
            f.Connect(1);
            f.Send(1, new JoinRoomPacket { RoomCode = "ZZZZZ" });
            Assert.Equal(new[] { ErrorCode.RoomNotFound }, f.ErrorsTo(1));
        }

        [Fact]
        public void HostKey_GrantsHostEvenWhenJoiningLater()
        {
            var f = new HubFixture();
            var room = f.Hub.CreateRoom()!;
            f.Connect(1);
            f.Send(1, new JoinRoomPacket { RoomCode = room.Code });
            f.Connect(2);
            f.Send(2, new JoinRoomPacket { RoomCode = room.Code, HostKey = room.HostKey });

            Assert.Equal(2, f.Sink.LastTo<HostChangedPacket>(1).HostPlayerId);
            Assert.Equal(2, f.Sink.LastTo<RoomStatePacket>(2).HostPlayerId);
        }

        [Fact]
        public void HostLeaving_PassesHostToNextPlayer()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(3);
            f.Send(1, new LeaveRoomPacket());

            Assert.Equal(2, f.Sink.LastTo<HostChangedPacket>(3).HostPlayerId);
            Assert.Equal(PlayerLeftReason.Left, f.Sink.LastTo<PlayerLeftPacket>(3).Reason);
        }

        [Fact]
        public void FullRoom_RejectsJoin()
        {
            var f = new HubFixture(new XcServerOptions { MaxPlayersPerRoom = 2 });
            string code = f.CreateRoomWithPlayers(2);
            f.Connect(3);
            f.Send(3, new JoinRoomPacket { RoomCode = code });

            Assert.Equal(new[] { ErrorCode.RoomFull }, f.ErrorsTo(3));
        }

        [Fact]
        public void JoiningTwice_IsRejected()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(1);
            f.Send(1, new JoinRoomPacket { RoomCode = code });
            Assert.Equal(new[] { ErrorCode.AlreadyInRoom }, f.ErrorsTo(1));
        }

        [Fact]
        public void RoomPacketsWithoutRoom_AreRejected()
        {
            var f = new HubFixture();
            f.Connect(1);
            f.MakeReady(1);
            Assert.Equal(new[] { ErrorCode.NotInRoom }, f.ErrorsTo(1));
        }

        [Fact]
        public void OnlyHost_CanSelectLevel()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.SelectDemoLevel(hostId: 2);
            Assert.Equal(new[] { ErrorCode.NotHost }, f.ErrorsTo(2));
        }

        [Fact]
        public void SelectingLevel_PreservesReadyStates()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.SelectDemoLevel();
            f.MakeReady(2);
            Assert.True(f.Sink.LastTo<PlayerStateChangedPacket>(1).IsReady);

            f.SelectDemoLevel();

            PlayerStateChangedPacket last = f.Sink.To<PlayerStateChangedPacket>(1).Last(p => p.PlayerId == 2);
            Assert.True(last.IsReady);
            Assert.Equal(MapAvailability.Unknown, last.MapAvailability);
            Assert.Equal("Demo", f.Sink.LastTo<SelectLevelPacket>(2).Selection.SongName);
        }

        [Fact]
        public void Ready_StaysStickyBeforeSelectionAndDuringDownload()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(1);
            f.MakeReady(1);
            Assert.Empty(f.ErrorsTo(1));
            Assert.True(f.Sink.LastTo<PlayerStateChangedPacket>(1).IsReady);

            f.SelectDemoLevel();
            f.Send(1, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Downloading });
            Assert.Empty(f.ErrorsTo(1));

            PlayerStateChangedPacket state = f.Sink.LastTo<PlayerStateChangedPacket>(1);
            Assert.True(state.IsReady);
            Assert.Equal(MapAvailability.Downloading, state.MapAvailability);
        }

        [Fact]
        public void Settings_AreClampedAndBroadcast()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(3);
            f.Send(1, new RoomSettingsPacket { Settings = new RoomSettings { MaxPlayers = 1, ResultsTimeoutSec = 999, AllowScoreSubmission = true } });

            RoomSettings applied = f.Sink.LastTo<RoomSettingsPacket>(2).Settings;
            Assert.Equal(3, applied.MaxPlayers); // never below the current player count
            Assert.Equal(RoomSettings.MaxResultsTimeoutSec, applied.ResultsTimeoutSec);
            Assert.True(applied.AllowScoreSubmission);
        }

        [Fact]
        public void Kick_RemovesTargetAndTellsEverybody()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(3);
            f.Send(1, new KickPlayerPacket { PlayerId = 3 });

            Assert.Equal(new[] { ErrorCode.Kicked }, f.ErrorsTo(3));
            Assert.Equal(PlayerLeftReason.Kicked, f.Sink.LastTo<PlayerLeftPacket>(2).Reason);

            // The kicked player can join again (not banned) and is a normal room-less player now.
            f.MakeReady(3);
            Assert.Equal(ErrorCode.NotInRoom, f.ErrorsTo(3).Last());
        }

        [Fact]
        public void NonHost_CannotKickOrTransfer()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.Send(2, new KickPlayerPacket { PlayerId = 1 });
            f.Send(2, new TransferHostPacket { PlayerId = 2 });
            Assert.Equal(new[] { ErrorCode.NotHost, ErrorCode.NotHost }, f.ErrorsTo(2));
        }

        [Fact]
        public void TransferHost_ChangesHost()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.Send(1, new TransferHostPacket { PlayerId = 2 });
            Assert.Equal(2, f.Sink.LastTo<HostChangedPacket>(1).HostPlayerId);

            f.SelectDemoLevel(hostId: 1);
            Assert.Equal(ErrorCode.NotHost, f.ErrorsTo(1).Last());
        }

        [Fact]
        public void Disconnect_RemovesPlayerFromRoom()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.Hub.OnDisconnected(2);
            Assert.Equal(PlayerLeftReason.Disconnected, f.Sink.LastTo<PlayerLeftPacket>(1).Reason);
        }

        [Fact]
        public void EmptyRoom_IsDeletedAfterTimeout()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(1);
            f.Send(1, new LeaveRoomPacket());

            f.Clock.Advance(f.Options.EmptyRoomTimeoutSec * 1000 - 1);
            f.Hub.Tick();
            Assert.NotNull(f.Hub.GetRoomSummary(code));

            f.Clock.Advance(1);
            f.Hub.Tick();
            Assert.Null(f.Hub.GetRoomSummary(code));
        }

        [Fact]
        public void RoomLimit_IsEnforced()
        {
            var f = new HubFixture(new XcServerOptions { MaxRooms = 2 });
            Assert.NotNull(f.Hub.CreateRoom());
            Assert.NotNull(f.Hub.CreateRoom());
            Assert.Null(f.Hub.CreateRoom());
        }
    
        [Fact]
        public void Pings_AreBroadcastToTheRoomEveryTwoSeconds()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.Sink.RoundTrips[1] = 12;
            f.Sink.RoundTrips[2] = 80_000;   // capped at ushort.MaxValue
            f.Hub.Tick();

            XC.Protocol.Packets.Lobby.PlayerPingsPacket pings = f.Sink.LastTo<XC.Protocol.Packets.Lobby.PlayerPingsPacket>(2);
            Assert.Contains((1, (ushort)12), pings.Pings);
            Assert.Contains((2, ushort.MaxValue), pings.Pings);

            int before = f.Sink.To<XC.Protocol.Packets.Lobby.PlayerPingsPacket>(1).Count();
            f.Clock.Advance(1000);
            f.Hub.Tick();
            Assert.Equal(before, f.Sink.To<XC.Protocol.Packets.Lobby.PlayerPingsPacket>(1).Count());
            f.Clock.Advance(1000);
            f.Hub.Tick();
            Assert.Equal(before + 1, f.Sink.To<XC.Protocol.Packets.Lobby.PlayerPingsPacket>(1).Count());
        }
    
        [Theory]
        [InlineData("")]
        [InlineData("quest-player")]
        [InlineData("Quest-User")]
        public void Connect_WithoutUniqueUserId_NeverReplacesAnotherSession(string sharedUserId)
        {
            var f = new HubFixture();
            foreach (int sessionId in new[] { 1, 2 })
            {
                f.Hub.OnConnected(sessionId);
                f.Hub.OnPacket(sessionId, new XC.Protocol.Packets.Connection.HelloPacket { ProtocolVersion = XC.Protocol.ProtocolInfo.ProtocolVersion, UserId = sharedUserId, UserName = "QuestPlayer" });
            }

            Assert.DoesNotContain(f.Sink.Disconnects, d => d.Reason.Code == ErrorCode.Replaced);
        }

        [Fact]
        public void Reconnect_SameUser_ReplacesOldSession_AndKeepsHost()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(2);   // user1 is host
            f.Hub.OnConnected(7);
            f.Hub.OnPacket(7, new XC.Protocol.Packets.Connection.HelloPacket { ProtocolVersion = XC.Protocol.ProtocolInfo.ProtocolVersion, UserId = "user1", UserName = "Again" });

            Assert.Contains(f.Sink.Disconnects, d => d.SessionId == 1 && d.Reason.Code == ErrorCode.Replaced);
            f.Send(7, new JoinRoomPacket { RoomCode = code });
            Assert.Equal(7, f.Sink.LastTo<HostChangedPacket>(2).HostPlayerId);
        }
    
        [Fact]
        public void MapProgress_IsRelayedToTheOthers_Clamped()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.Send(2, new MapProgressPacket { Percent = 250 });

            PlayerMapProgressPacket atHost = f.Sink.LastTo<PlayerMapProgressPacket>(1);
            Assert.Equal(2, atHost.PlayerId);
            Assert.Equal(100, atHost.Percent);
            Assert.Empty(f.Sink.To<PlayerMapProgressPacket>(2));
        }

        [Fact]
        public void RoomState_RedactsPrivateUserIds()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);

            RoomStatePacket state = f.Sink.LastTo<RoomStatePacket>(2);
            Assert.All(state.Players, p => Assert.Equal(string.Empty, p.Info.UserId));
            Assert.Equal(string.Empty, f.Sink.LastTo<PlayerJoinedPacket>(1).Player.Info.UserId);
        }

        [Fact]
        public void ReconnectHostGrace_ExpiresAfterTimeout()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(2);   // user1 is host
            f.Hub.OnConnected(7);
            f.Hub.OnPacket(7, new XC.Protocol.Packets.Connection.HelloPacket
            {
                ProtocolVersion = XC.Protocol.ProtocolInfo.ProtocolVersion,
                UserId = "user1",
                UserName = "Again",
            });

            f.AdvanceWithHeartbeats(61_000, 2, 7);
            f.Send(7, new JoinRoomPacket { RoomCode = code });
            Assert.Equal(2, f.Sink.LastTo<RoomStatePacket>(7).HostPlayerId);
        }
    }
}
