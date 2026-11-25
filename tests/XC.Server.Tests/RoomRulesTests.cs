#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>Room rules (#5): forbidden mods block ready and force start.</summary>
    public sealed class RoomRulesTests
    {
        private static HubFixture RoomWithIntroSkipUser()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            var mods = new ClientModsPacket();
            mods.ModIds.Add("introskip");   // case does not matter
            f.Send(2, mods);
            f.SelectDemoLevel();
            return f;
        }

        private static RoomRulesPacket Forbid(params string[] ids)
        {
            var rules = new RoomRulesPacket();
            rules.ForbiddenModIds.AddRange(ids);
            return rules;
        }

        [Fact]
        public void ForbiddenMod_BlocksReady_WithHelpfulMessage()
        {
            var f = RoomWithIntroSkipUser();
            f.Send(1, Forbid("IntroSkip"));
            f.MakeReady(2);

            ErrorPacket error = f.Sink.To<ErrorPacket>(2).Last();
            Assert.Equal(ErrorCode.ForbiddenMods, error.Code);
            Assert.Contains("IntroSkip", error.Message);
            Assert.True(f.Sink.To<PlayerStateChangedPacket>(1).Last(p => p.PlayerId == 2).ViolatesRules);
        }

        [Fact]
        public void NewRules_UnreadyViolators_AndAreBroadcast()
        {
            var f = RoomWithIntroSkipUser();
            f.MakeReady(1, 2);
            f.Send(1, Forbid(" IntroSkip ", "IntroSkip", ""));

            Assert.Equal(new[] { "IntroSkip" }, f.Sink.LastTo<RoomRulesPacket>(2).ForbiddenModIds);
            PlayerStateChangedPacket state = f.Sink.To<PlayerStateChangedPacket>(1).Last(p => p.PlayerId == 2);
            Assert.False(state.IsReady);
            Assert.True(state.ViolatesRules);
            Assert.True(f.Sink.To<PlayerStateChangedPacket>(1).Last(p => p.PlayerId == 1).IsReady);
        }

        [Fact]
        public void ForceStart_LeavesViolatorsOut()
        {
            var f = RoomWithIntroSkipUser();
            f.Send(1, Forbid("IntroSkip"));
            f.Send(1, new SetPlayerStatePacket { MapAvailability = MapAvailability.Ready });
            f.Send(2, new SetPlayerStatePacket { MapAvailability = MapAvailability.Ready });

            f.Send(1, new StartRequestPacket { Force = true });

            Assert.Equal(new[] { 1 }, f.Sink.LastTo<LoadLevelPacket>(2).ParticipantIds);
        }

        [Fact]
        public void ChangingMods_ReevaluatesTheRoom()
        {
            var f = RoomWithIntroSkipUser();
            f.Send(1, Forbid("IntroSkip"));
            f.Send(2, new ClientModsPacket());   // user disabled IntroSkip and reconnected its list

            Assert.False(f.Sink.To<PlayerStateChangedPacket>(1).Last(p => p.PlayerId == 2).ViolatesRules);
            f.MakeReady(2);
            Assert.True(f.Sink.To<PlayerStateChangedPacket>(1).Last(p => p.PlayerId == 2).IsReady);
        }

        [Fact]
        public void RoomState_ContainsRulesAndViolators()
        {
            var f = RoomWithIntroSkipUser();
            f.Send(1, Forbid("IntroSkip"));
            string code = f.Sink.LastTo<RoomStatePacket>(1).RoomCode;
            f.Connect(3);
            f.Send(3, new JoinRoomPacket { RoomCode = code });

            RoomStatePacket state = f.Sink.LastTo<RoomStatePacket>(3);
            Assert.Equal(new[] { "IntroSkip" }, state.ForbiddenModIds);
            Assert.Equal(new[] { 2 }, state.RuleViolatorIds);
        }

        [Fact]
        public void OnlyHost_ChangesRules()
        {
            var f = RoomWithIntroSkipUser();
            f.Send(2, Forbid("Anything"));
            Assert.Equal(ErrorCode.NotHost, f.ErrorsTo(2).Last());
        }
    }
}
