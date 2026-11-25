#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>Players suggest levels/modifiers to the host (vanilla-style lobby).</summary>
    public sealed class SuggestionTests
    {
        private static Suggestion LevelSuggestion() => new Suggestion { Level = HubFixture.DemoSelection(), HasModifiers = true, Modifiers = ModifierFlags.NoFail };

        [Fact]
        public void Suggestion_IsBroadcastToEverybody()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(3);
            f.Send(2, new SuggestPacket { Suggestion = LevelSuggestion() });

            PlayerSuggestionPacket atHost = f.Sink.LastTo<PlayerSuggestionPacket>(1);
            Assert.Equal(2, atHost.PlayerId);
            Assert.Equal("Demo", atHost.Suggestion.Level!.SongName);
            Assert.Equal(ModifierFlags.NoFail, atHost.Suggestion.Modifiers);
            Assert.Single(f.Sink.To<PlayerSuggestionPacket>(3));
            Assert.Single(f.Sink.To<PlayerSuggestionPacket>(2));   // sender gets the confirmation
        }

        [Fact]
        public void LateJoiner_ReceivesExistingSuggestions()
        {
            var f = new HubFixture();
            string code = f.CreateRoomWithPlayers(2);
            f.Send(2, new SuggestPacket { Suggestion = LevelSuggestion() });
            f.Connect(3);
            f.Send(3, new JoinRoomPacket { RoomCode = code });

            Assert.Equal(2, f.Sink.LastTo<PlayerSuggestionPacket>(3).PlayerId);
        }

        [Fact]
        public void Suggestions_AreClearedAfterTheRound()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            f.Send(2, new SuggestPacket { Suggestion = LevelSuggestion() });
            f.SelectDemoLevel();
            f.MakeReady(1, 2);
            f.Send(1, new StartRequestPacket());
            f.Send(2, new SuggestPacket { Suggestion = LevelSuggestion() });   // not allowed during a round
            Assert.Equal(ErrorCode.InvalidState, f.ErrorsTo(2).Last());

            f.Send(1, new LevelLoadedPacket { Success = true });
            f.Send(2, new LevelLoadedPacket { Success = true });
            f.Send(1, new LevelFinishedPacket { Result = new PlayerResult { EndReason = LevelEndReason.Cleared } });
            f.Send(2, new LevelFinishedPacket { Result = new PlayerResult { EndReason = LevelEndReason.Cleared } });

            Assert.True(f.Sink.LastTo<PlayerSuggestionPacket>(1).Suggestion.IsEmpty);
        }
    }
}
