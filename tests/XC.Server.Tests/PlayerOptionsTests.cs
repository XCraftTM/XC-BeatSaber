#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>Per-player difficulty/modifiers and coming back after quitting (switch difficulty).</summary>
    public sealed class PlayerOptionsTests
    {
        private static PlayerOptions Hard() => new PlayerOptions { HasDifficulty = true, Difficulty = Difficulty.Hard };

        [Fact]
        public void Options_AreRelayed_AndSentToLateJoiners()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(2);
            f.Send(2, new SetPlayerOptionsPacket { Options = Hard() });
            Assert.Equal(Difficulty.Hard, f.Sink.LastTo<PlayerOptionsPacket>(1).Options.Difficulty);

            f.Connect(3);
            f.Send(3, new JoinRoomPacket { RoomCode = code });
            PlayerOptionsPacket atJoiner = f.Sink.LastTo<PlayerOptionsPacket>(3);
            Assert.Equal(2, atJoiner.PlayerId);
        }

        [Fact]
        public void QuitParticipant_MayJoinTheRunningRoundAgain()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.SelectDemoLevel();
            f.MakeReady(1, 2);
            f.Send(1, new StartRequestPacket());
            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });

            f.Send(2, new JoinRoundPacket());
            Assert.Equal(ErrorCode.InvalidState, f.ErrorsTo(2).Last());   // still playing

            f.Send(2, new LevelFinishedPacket { Result = new PlayerResult { EndReason = LevelEndReason.Quit } });
            int loadsBefore = f.Sink.To<LoadLevelPacket>(2).Count();
            f.Send(2, new JoinRoundPacket());
            Assert.Equal(loadsBefore + 1, f.Sink.To<LoadLevelPacket>(2).Count());
        }
    }
}
