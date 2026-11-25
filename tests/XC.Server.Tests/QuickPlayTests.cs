#nullable enable
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using XC.Server.Configuration;
using Xunit;

namespace XC.Server.Tests
{
    /// <summary>Quick Play rooms, public room list and code reroll.</summary>
    public sealed class QuickPlayTests
    {
        private static Suggestion Demo() => new Suggestion { Level = HubFixture.DemoSelection() };

        /// <summary>Real start timings (map wait + lobby countdown).</summary>
        private static HubFixture Real() => new HubFixture(new XcServerOptions());

        private static string JoinQuickPlay(HubFixture f, params int[] ids)
        {
            string code = f.Hub.FindQuickPlayRoom(DifficultyMask.All)!;
            foreach (int id in ids)
            {
                f.Connect(id);
                f.Send(id, new JoinRoomPacket { RoomCode = code });
            }

            return code;
        }

        private static void Ready(HubFixture f, params int[] ids)
        {
            foreach (int id in ids)
            {
                f.Send(id, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Unknown });
            }
        }

        [Fact]
        public void QuickPlay_ReusesOpenRoom_AndHasNoHost()
        {
            var f = new HubFixture();
            string first = JoinQuickPlay(f, 1);
            string second = JoinQuickPlay(f, 2);

            Assert.Equal(first, second);
            RoomStatePacket state = f.Sink.LastTo<RoomStatePacket>(2);
            Assert.Equal(RoomKind.QuickPlay, state.Kind);
            Assert.Equal(0, state.HostPlayerId);
            Assert.True(state.Settings.IsPublic);
        }

        [Fact]
        public void QuickPlay_DifferentDifficulties_GetDifferentRooms()
        {
            var f = new HubFixture();
            Assert.NotEqual(f.Hub.FindQuickPlayRoom(DifficultyMask.Easy), f.Hub.FindQuickPlayRoom(DifficultyMask.ExpertPlus));
        }

        [Fact]
        public void QuickPlay_AllReady_PicksSuggestion_WaitsForMaps_CountsDown_AndStarts()
        {
            HubFixture f = Real();
            JoinQuickPlay(f, 1, 2);
            f.Send(1, new SuggestPacket { Suggestion = Demo() });
            Ready(f, 1, 2);
            f.Hub.Tick();

            Assert.Equal("Demo", f.Sink.LastTo<SelectLevelPacket>(2).Selection.SongName);
            Assert.Equal(StartStage.WaitingForMaps, f.Sink.LastTo<RoomCountdownPacket>(2).Stage);

            f.Send(1, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            f.Send(2, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready });
            f.Hub.Tick();
            RoomCountdownPacket countdown = f.Sink.LastTo<RoomCountdownPacket>(2);
            Assert.Equal(StartStage.Countdown, countdown.Stage);
            Assert.Equal(f.Clock.NowMs + f.Options.StartCountdownSec * 1000L, countdown.EndServerMs);

            f.Clock.NowMs = countdown.EndServerMs;
            f.Hub.Tick();

            Assert.Equal(2, f.Sink.LastTo<LoadLevelPacket>(1).ParticipantIds.Count);
        }

        [Fact]
        public void QuickPlay_NoSuggestion_NoCountdown()
        {
            var f = new HubFixture();
            JoinQuickPlay(f, 1, 2);
            Ready(f, 1, 2);
            f.Hub.Tick();

            Assert.Empty(f.Sink.To<RoomCountdownPacket>(1));
        }

        [Fact]
        public void QuickPlay_NoSuggestion_PicksFromServerPool_WithAllowedDifficulty()
        {
            var options = new XcServerOptions { MapWaitSec = 0, StartCountdownSec = 0 };
            options.SongPool.Add(new PoolSong { LevelId = "custom_level_AA", SongName = "Only hard", Difficulties = { Difficulty.Hard } });
            options.SongPool.Add(new PoolSong { LevelId = "custom_level_BB", SongName = "Easy one", Difficulties = { Difficulty.Easy, Difficulty.ExpertPlus } });
            var f = new HubFixture(options);
            string code = f.Hub.FindQuickPlayRoom(DifficultyMask.Easy)!;
            foreach (int id in new[] { 1, 2 })
            {
                f.Connect(id);
                f.Send(id, new JoinRoomPacket { RoomCode = code });
            }

            Ready(f, 1, 2);
            f.Hub.Tick();

            LevelSelection picked = f.Sink.LastTo<SelectLevelPacket>(2).Selection;
            Assert.Equal("custom_level_BB", picked.Level.LevelId);
            Assert.Equal(Difficulty.Easy, picked.Level.Difficulty);
        }

        [Fact]
        public void Pool_SkipsSongsWithoutAllowedDifficulty()
        {
            var pool = new[] { new PoolSong { LevelId = "custom_level_AA", Difficulties = { Difficulty.Hard } } };
            Assert.Null(Rooms.QuickPlayCoordinator.FromPool(pool, DifficultyMask.Easy | DifficultyMask.Normal, new System.Random(1)));
            Assert.Equal(Difficulty.Hard, Rooms.QuickPlayCoordinator.FromPool(pool, DifficultyMask.All, new System.Random(1))!.Level.Difficulty);
        }

        [Fact]
        public void QuickPlay_HalfReady_StartsAfterWait()
        {
            HubFixture f = Real();
            JoinQuickPlay(f, 1, 2);
            f.Send(2, new SuggestPacket { Suggestion = Demo() });
            Ready(f, 1);
            f.Hub.Tick();
            Assert.Empty(f.Sink.To<RoomCountdownPacket>(1));

            f.Clock.Advance(f.Options.QuickPlayPartialReadyWaitSec * 1000L);
            f.Hub.Tick();
            Assert.Equal(StartStage.WaitingForMaps, f.Sink.LastTo<RoomCountdownPacket>(1).Stage);
        }

        [Fact]
        public void QuickPlay_Unready_WhileWaitingForMaps_Cancels()
        {
            HubFixture f = Real();
            JoinQuickPlay(f, 1);
            f.Send(1, new SuggestPacket { Suggestion = Demo() });
            Ready(f, 1);
            f.Hub.Tick();
            f.Send(1, new SetPlayerStatePacket { IsReady = false, MapAvailability = MapAvailability.Ready });
            f.Hub.Tick();

            Assert.Equal(StartStage.None, f.Sink.LastTo<RoomCountdownPacket>(1).Stage);
        }

        [Fact]
        public void QuickPlay_PlayersCannotSelectLevels()
        {
            var f = new HubFixture();
            JoinQuickPlay(f, 1);
            f.SelectDemoLevel(1);
            Assert.Equal(ErrorCode.NotHost, f.ErrorsTo(1).Last());
        }

        [Fact]
        public void QuickPlay_SuggestionOutsideFilter_IsRejected()
        {
            var f = new HubFixture();
            string code = f.Hub.FindQuickPlayRoom(DifficultyMask.Easy)!;
            f.Connect(1);
            f.Send(1, new JoinRoomPacket { RoomCode = code });
            f.Send(1, new SuggestPacket { Suggestion = Demo() });   // demo level is not Easy
            Assert.Equal(ErrorCode.InvalidState, f.ErrorsTo(1).Last());
        }

        [Fact]
        public void PublicRooms_ListsOnlyPublicRoomsWithPlayers()
        {
            var f = new HubFixture();
            f.CreateRoomWithPlayers(2);
            Assert.Empty(f.Hub.GetPublicRooms());

            RoomSettings settings = f.Sink.LastTo<RoomStatePacket>(1).Settings.Copy();
            settings.IsPublic = true;
            f.Send(1, new RoomSettingsPacket { Settings = settings });
            JoinQuickPlay(f, 3);

            Assert.Equal(new[] { "Custom", "QuickPlay" }, f.Hub.GetPublicRooms().Select(r => r.Kind));
            Assert.Equal(2, f.Hub.GetPublicRooms()[0].PlayerCount);
        }

        [Fact]
        public void Reroll_ChangesCode_OldCodeStopsWorking()
        {
            var f = new HubFixture();
            string oldCode = f.CreateRoomWithPlayers(2);
            f.Send(2, new RerollCodePacket());
            Assert.Equal(ErrorCode.NotHost, f.ErrorsTo(2).Last());

            f.Send(1, new RerollCodePacket());
            string newCode = f.Sink.LastTo<RoomCodeChangedPacket>(2).RoomCode;
            Assert.NotEqual(oldCode, newCode);
            Assert.Null(f.Hub.GetRoomSummary(oldCode));
            Assert.NotNull(f.Hub.GetRoomSummary(newCode));

            f.Connect(3);
            f.Send(3, new JoinRoomPacket { RoomCode = oldCode });
            Assert.Equal(ErrorCode.RoomNotFound, f.ErrorsTo(3).Last());
            f.Send(3, new JoinRoomPacket { RoomCode = newCode });
            Assert.Equal(newCode, f.Sink.LastTo<RoomStatePacket>(3).RoomCode);

            f.Send(2, new SuggestPacket { Suggestion = Demo() });   // members still routed to the room
            Assert.Equal(2, f.Sink.LastTo<PlayerSuggestionPacket>(1).PlayerId);
        }
    
        [Fact]
        public void QuickPlay_PicksMostSuggestedLevel_TieGoesToTheFirst()
        {
            HubFixture f = Real();
            JoinQuickPlay(f, 1, 2, 3);
            LevelSelection other = HubFixture.DemoSelection();
            other.Level.LevelId = "custom_level_OTHER";
            other.SongName = "Other";
            f.Send(1, new SuggestPacket { Suggestion = new Suggestion { Level = other } });   // first, but alone
            f.Clock.Advance(1000);
            f.Send(2, new SuggestPacket { Suggestion = Demo() });
            f.Clock.Advance(1000);
            f.Send(3, new SuggestPacket { Suggestion = Demo() });
            Ready(f, 1, 2, 3);
            f.Hub.Tick();

            Assert.Equal("Demo", f.Sink.LastTo<SelectLevelPacket>(1).Selection.SongName);
        }

        [Fact]
        public void QuickPlay_Tie_GoesToTheEarliestSuggestion()
        {
            HubFixture f = Real();
            JoinQuickPlay(f, 1, 2);
            LevelSelection other = HubFixture.DemoSelection();
            other.Level.LevelId = "custom_level_OTHER";
            other.SongName = "Other";
            f.Send(2, new SuggestPacket { Suggestion = new Suggestion { Level = other } });
            f.Clock.Advance(1000);
            f.Send(1, new SuggestPacket { Suggestion = Demo() });
            Ready(f, 1, 2);
            f.Hub.Tick();

            Assert.Equal("Other", f.Sink.LastTo<SelectLevelPacket>(1).Selection.SongName);
        }

        [Fact]
        public void RoomCodes_NeverContainBlockedLetterGroups()
        {
            Assert.True(XC.Server.Rooms.RoomCodeGenerator.IsBlocked("XFUCK"));
            Assert.False(XC.Server.Rooms.RoomCodeGenerator.IsBlocked("K7QXM"));
            for (int i = 0; i < 2000; i++)
            {
                Assert.False(XC.Server.Rooms.RoomCodeGenerator.IsBlocked(XC.Server.Rooms.RoomCodeGenerator.CreateRoomCode()));
            }
        }
    }
}
