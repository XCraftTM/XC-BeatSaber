#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using XC.Server.Configuration;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>Song selection modes, countdown length and round flow per room setting.</summary>
    public sealed class SongSelectionTests
    {
        private static void SetMode(HubFixture f, SongPickMode mode, byte countdownSec = 0)
        {
            RoomSettings settings = f.Sink.LastTo<RoomStatePacket>(1).Settings.Copy();
            settings.SongSelection = mode;
            settings.CountdownSec = countdownSec;
            f.Send(1, new RoomSettingsPacket { Settings = settings });
        }

        private static void PlayRound(HubFixture f, params int[] ids)
        {
            f.SelectDemoLevel(f.Sink.Sent.Select(s => s.Packet).OfType<PickerChangedPacket>().LastOrDefault()?.PlayerId ?? 1);
            f.MakeReady(ids);
            f.Send(1, new StartRequestPacket { Force = true });
            foreach (int id in ids)
            {
                f.Send(id, new LevelLoadedPacket { Success = true });
            }

            foreach (int id in ids)
            {
                f.Send(id, new LevelFinishedPacket { Result = new PlayerResult { EndReason = LevelEndReason.Cleared } });
            }
        }

        private static LevelSelection Other()
        {
            LevelSelection other = HubFixture.DemoSelection();
            other.Level.LevelId = "custom_level_OTHER";
            other.SongName = "Other";
            return other;
        }

        [Fact]
        public void RoundRobin_PickerRotates_AndOnlyPickerOrHostSelects()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(3);
            SetMode(f, SongPickMode.RoundRobin);

            f.SelectDemoLevel(3);
            Assert.Equal(ErrorCode.NotHost, f.ErrorsTo(3).Last());

            PlayRound(f, 1, 2, 3);
            Assert.Equal(2, f.Sink.LastTo<PickerChangedPacket>(1).PlayerId);
            f.Send(2, new SelectLevelPacket { Selection = Other() });
            Assert.Equal("Other", f.Sink.LastTo<SelectLevelPacket>(3).Selection.SongName);
        }

        [Fact]
        public void Vote_MostSuggestedLevelIsPlayed()
        {
            var f = new HubFixture(new XcServerOptions { MapWaitSec = 40, StartCountdownSec = 0 });
            f.CreateRoomWithPlayers(3);
            SetMode(f, SongPickMode.Vote);
            f.SelectDemoLevel();   // host votes "Demo"
            f.Send(2, new SuggestPacket { Suggestion = new Suggestion { Level = Other() } });
            f.Send(3, new SuggestPacket { Suggestion = new Suggestion { Level = Other() } });
            f.MakeReady(1, 2, 3);
            f.Send(1, new StartRequestPacket { Force = true });
            Assert.Equal("Other", f.Sink.LastTo<SelectLevelPacket>(2).Selection.SongName);

            // Everybody reports the voted map, then the round loads it.
            foreach (int id in new[] { 1, 2, 3 })
            {
                f.Send(id, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            }

            f.Hub.Tick();
            Assert.Equal("custom_level_OTHER", f.Sink.LastTo<LoadLevelPacket>(1).Selection.Level.LevelId);
        }

        [Fact]
        public void Vote_NotAllReady_DoesNotMutateSelection()
        {
            var f = new HubFixture(new XcServerOptions { MapWaitSec = 40, StartCountdownSec = 0 });
            f.CreateRoomWithPlayers(3);
            SetMode(f, SongPickMode.Vote);
            f.SelectDemoLevel();
            f.Send(2, new SuggestPacket { Suggestion = new Suggestion { Level = Other() } });
            f.Send(3, new SuggestPacket { Suggestion = new Suggestion { Level = Other() } });
            f.MakeReady(1, 2);   // player 3 is not ready

            int selectionsBefore = f.Sink.To<SelectLevelPacket>(2).Count();
            f.Send(1, new StartRequestPacket { Force = false });

            Assert.Equal(ErrorCode.NotAllReady, f.ErrorsTo(1).Last());
            Assert.Equal(selectionsBefore, f.Sink.To<SelectLevelPacket>(2).Count());
        }

        [Fact]
        public void Countdown_UsesTheRoomSetting()
        {
            var f = new HubFixture(new XcServerOptions { MapWaitSec = 0 });
            f.CreateRoomWithPlayers(2);
            SetMode(f, SongPickMode.HostPicks, countdownSec: 9);
            f.SelectDemoLevel();
            f.MakeReady(1, 2);
            f.Send(1, new StartRequestPacket { Force = true });

            Assert.Equal(f.Clock.NowMs + 9000, f.Sink.LastTo<RoomCountdownPacket>(1).EndServerMs);
        }
    }
}
