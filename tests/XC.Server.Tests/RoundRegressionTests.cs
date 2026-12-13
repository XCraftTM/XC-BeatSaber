using System.Linq;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using XC.Server.Configuration;
using Xunit;

namespace XC.Server.Tests;

/// <summary>Regression coverage for room transitions and packet encoding.</summary>
public sealed class RoundRegressionTests
{
    private static HubFixture Playing(int count, out string code)
    {
        var f = new HubFixture();
        code = f.CreateRoomWithPlayers(count);
        f.SelectDemoLevel();
        var ids = Enumerable.Range(1, count).ToArray();
        f.MakeReady(ids);
        f.Send(1, new StartRequestPacket());
        foreach (var id in ids) f.Send(id, new LevelLoadedPacket { Success = true });
        Assert.Equal(count, f.Sink.LastTo<LevelStartPacket>(1).ParticipantIds.Count);
        f.Clock.Advance(4000);
        return f;
    }
    private static void Join(HubFixture f, int id, string code)
    {
        f.Connect(id);
        f.Send(id, new JoinRoomPacket { RoomCode = code });
        f.Send(id, new SetPlayerStatePacket { MapAvailability = MapAvailability.Ready });
        f.Send(id, new JoinRoundPacket());
        Assert.Empty(f.ErrorsTo(id));
    }

    [Fact]
    public void UnityLoadCanOutlastHeartbeatWithoutDisconnecting()
    {
        var f = new HubFixture();
        f.CreateRoomWithPlayers(2);
        f.SelectDemoLevel();
        f.MakeReady(1, 2);
        f.Send(1, new StartRequestPacket());
        f.Send(1, new LevelLoadedPacket { Success = true });
        f.AdvanceWithHeartbeats(23000, 1);
        f.Send(2, new LevelLoadedPacket { Success = true });
        Assert.Contains(2, f.Sink.LastTo<LevelStartPacket>(1).ParticipantIds);
    }

    [Fact]
    public void DeadlineAppliesEvenIfTheLoadReplyBeatsTheNextServerTick()
    {
        var f = new HubFixture();
        f.CreateRoomWithPlayers(2);
        f.SelectDemoLevel();
        f.MakeReady(1, 2);
        f.Send(1, new StartRequestPacket());
        f.Send(1, new LevelLoadedPacket { Success = true });
        f.Clock.Advance(f.Options.LoadTimeoutSec * 1000L);
        f.Send(2, new LevelLoadedPacket { Success = true });
        Assert.Contains(ErrorCode.RoundCancelled, f.ErrorsTo(2));
        Assert.DoesNotContain(2, f.Sink.LastTo<LevelStartPacket>(1).ParticipantIds);
    }

    [Fact]
    public void ReplacingOnePlayerInFullRoomKeepsPacketsEncodable()
    {
        var f = Playing(10, out var code);
        f.Send(10, new LeaveRoomPacket());
        Join(f, 11, code);
        var p = f.Sink.LastTo<LoadLevelPacket>(11);
        Assert.Equal(10, p.ParticipantIds.Count);
        Assert.DoesNotContain(10, p.ParticipantIds);
        f.Send(11, new LevelLoadedPacket { Success = true });
        f.Send(1, new StopRoundPacket());
        var results = f.Sink.LastTo<ResultsPacket>(1);
        Assert.Equal(10, results.Results.Count);
        Assert.Contains(results.Results, r => r.PlayerId == 11);
        Assert.DoesNotContain(results.Results, r => r.PlayerId == 10);
    }

    [Fact]
    public void OtherJoinerLoadingIsNotAnnouncedAsPlaying()
    {
        var f = Playing(2, out var code);
        Join(f, 3, code);
        Join(f, 4, code);
        f.Send(3, new LevelLoadedPacket { Success = true });
        f.Send(4, new LevelLoadedPacket { Success = false });
        Assert.DoesNotContain(4, f.Sink.LastTo<LevelStartPacket>(1).ParticipantIds);
        Assert.DoesNotContain(f.Sink.To<LevelStartPacket>(4), p => p.ParticipantIds.Contains(4));
    }

    [Fact]
    public void TimedOutLateJoinerReceivesResolution()
    {
        var f = Playing(2, out var code);
        Join(f, 3, code);
        f.Sink.Clear();
        f.AdvanceWithHeartbeats(f.Options.LoadTimeoutSec * 1000L + 1, 1, 2, 3);
        Assert.Contains(ErrorCode.RoundCancelled, f.ErrorsTo(3));
        f.Send(3, new JoinRoundPacket());
        Assert.Single(f.Sink.To<LoadLevelPacket>(3));
    }

    [Fact]
    public void JumpInRespectsRoomRules()
    {
        var f = new HubFixture();
        f.CreateRoomWithPlayers(2);
        f.Send(2, new ClientModsPacket { ModIds = { "IntroSkip" } });
        f.Send(1, new RoomRulesPacket { ForbiddenModIds = { "IntroSkip" } });
        f.SelectDemoLevel();
        f.Send(1, new SetPlayerStatePacket { MapAvailability = MapAvailability.Ready });
        f.Send(2, new SetPlayerStatePacket { MapAvailability = MapAvailability.Ready });
        f.Send(1, new StartRequestPacket { Force = true });
        f.Send(1, new LevelLoadedPacket { Success = true });
        Assert.DoesNotContain(2, f.Sink.LastTo<LevelStartPacket>(2).ParticipantIds);
        f.Send(2, new JoinRoundPacket());
        Assert.DoesNotContain(2, f.Sink.LastTo<LoadLevelPacket>(2).ParticipantIds);
    }

    [Fact]
    public void QuickPlayMissingModsDoesNotImmediatelyRetrySameSelection()
    {
        var f = new HubFixture(new XcServerOptions());
        var code = f.Hub.FindQuickPlayRoom(DifficultyMask.All)!;
        f.Connect(1);
        f.Send(1, new JoinRoomPacket { RoomCode = code });
        f.Send(1, new SuggestPacket { Suggestion = new Suggestion { Level = HubFixture.DemoSelection() } });
        f.Send(1, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Unknown });
        f.Hub.Tick();
        f.Send(1, new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.MissingMods });
        f.Hub.Tick();
        Assert.Equal(StartStage.None, f.Sink.LastTo<RoomCountdownPacket>(1).Stage);
        f.Clock.Advance(50);
        f.Hub.Tick();
        Assert.Single(f.Sink.To<SelectLevelPacket>(1));
    }

    [Fact]
    public void SuggestionPreservesRequirements()
    {
        var l = HubFixture.DemoSelection();
        l.RequiredCapabilities.Add("Chroma");
        var wire = new PacketSerializer();
        byte[] bytes = wire.Encode(new SuggestPacket { Suggestion = new Suggestion { Level = l } });
        var p = (SuggestPacket)wire.Decode(bytes, 0, bytes.Length);
        Assert.Contains("Chroma", p.Suggestion.Level!.RequiredCapabilities);
    }
}

/// <summary>Wire and membership controls.</summary>
public sealed class RoundControlTests
{
    [Fact]
    public void DirectSelectionKeepsModRequirements()
    {
        var selection = HubFixture.DemoSelection();
        selection.RequiredCapabilities.Add("Chroma");
        var wire = new PacketSerializer();
        byte[] bytes = wire.Encode(new SelectLevelPacket { Selection = selection });
        var packet = (SelectLevelPacket)wire.Decode(bytes, 0, bytes.Length);
        Assert.Contains("Chroma", packet.Selection.RequiredCapabilities);
    }

    [Fact]
    public void TenSimultaneousPlayersFitWhenThereIsNoReplacement()
    {
        var f = new HubFixture();
        f.CreateRoomWithPlayers(10);
        f.SelectDemoLevel();
        f.MakeReady(Enumerable.Range(1, 10).ToArray());
        f.Send(1, new StartRequestPacket());
        var load = f.Sink.LastTo<LoadLevelPacket>(1);
        Assert.Equal(10, load.ParticipantIds.Count);
        new PacketSerializer().Encode(load);
    }

    [Fact]
    public void RejectedVoiceSwitchKeepsServerMembershipInPreviousChannel()
    {
        var f = new HubFixture(new XcServerOptions { MaxVoicePeersPerChannel = 2 });
        byte[] a = VoiceChannelKey.FromLobbyCode("alpha");
        byte[] b = VoiceChannelKey.FromLobbyCode("bravo");
        for (int id = 1; id <= 4; id++)
        {
            f.Connect(id);
            f.Send(id, new XC.Protocol.Packets.Voice.JoinVoiceChannelPacket { ChannelKey = id <= 2 ? a : b });
        }
        f.Send(1, new XC.Protocol.Packets.Voice.JoinVoiceChannelPacket { ChannelKey = b });
        Assert.Contains(ErrorCode.RoomFull, f.ErrorsTo(1));
        f.Send(2, new XC.Protocol.Packets.Voice.VoiceAudioPacket { Sequence = 1, OpusFrame = new byte[] { 1 } });
        Assert.Equal(2, f.Sink.LastTo<XC.Protocol.Packets.Voice.VoiceAudioPacket>(1).SenderId);
    }
}
