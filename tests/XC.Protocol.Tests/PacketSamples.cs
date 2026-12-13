#nullable enable
using System;
using System.Collections.Generic;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Packets.Voice;

namespace XC.Protocol.Tests
{
    /// <summary>
    /// Builds one packet instance per packet id. "Max" instances fill every string
    /// and list up to its limit with 3-byte UTF-8 characters (worst case for size).
    /// </summary>
    internal static class PacketSamples
    {
        // '€' is encoded as 3 bytes in UTF-8, the worst case allowed by our limits.
        private const char WideChar = '€';

        public static IXcPacket Create(PacketId id, bool max)
        {
            string S(int maxLength, string typical) => max ? new string(WideChar, maxLength) : typical;
            int N(int maxCount, int typical) => max ? maxCount : typical;

            switch (id)
            {
                case PacketId.Hello:
                {
                    var p = new HelloPacket
                    {
                        ProtocolVersion = ProtocolInfo.ProtocolVersion,
                        ModVersion = S(HelloPacket.MaxModVersionLength, "0.1.0"),
                        UserId = S(ProtocolInfo.MaxUserIdLength, "76561198000000000"),
                        UserName = S(ProtocolInfo.MaxPlayerNameLength, "Erik"),
                        Platform = Platform.Steam,
                    };
                    for (int i = 0; i < N(HelloPacket.MaxCapabilities, 2); i++)
                    {
                        p.Capabilities.Add(S(HelloPacket.MaxCapabilityLength, "XC.Module" + i));
                    }

                    return p;
                }

                case PacketId.Welcome:
                    return new WelcomePacket { PlayerId = 42, ServerVersion = S(WelcomePacket.MaxServerVersionLength, "0.1.0"), ServerTimeMs = 1_764_000_000_000 };
                case PacketId.Error:
                    return new ErrorPacket { Code = ErrorCode.RoomFull, Message = S(ErrorPacket.MaxMessageLength, "Room is full."), IsFatal = true };
                case PacketId.Ping:
                    return new PingPacket { ClientTimeMs = 123_456 };
                case PacketId.Pong:
                    return new PongPacket { ClientTimeMs = 123_456, ServerTimeMs = long.MaxValue };
                case PacketId.JoinRoom:
                    return new JoinRoomPacket { RoomCode = S(ProtocolInfo.RoomCodeLength, "ABCDE"), HostKey = S(JoinRoomPacket.MaxHostKeyLength, "") };
                case PacketId.RoomState:
                {
                    var p = new RoomStatePacket
                    {
                        RoomCode = S(ProtocolInfo.RoomCodeLength, "ABCDE"),
                        Phase = RoomPhase.Playing,
                        HostPlayerId = 7,
                        Settings = Settings(),
                        Selection = Selection(max),
                        RoundStartTimeServerMs = 99,
                        Kind = RoomKind.QuickPlay,
                        Difficulties = DifficultyMask.Expert | DifficultyMask.ExpertPlus,
                        StartStage = StartStage.WaitingForMaps,
                        CountdownEndServerMs = 5_000,
                        PickerPlayerId = 3,
                        VoiceToken = S(RoomStatePacket.MaxVoiceTokenLength, "voice-tok"),
                    };
                    for (int i = 0; i < N(ProtocolInfo.MaxPlayersPerRoom, 3); i++)
                    {
                        p.Players.Add(Player(i, max));
                        p.RuleViolatorIds.Add(i + 1);
                    }

                    for (int i = 0; i < N(ProtocolInfo.MaxForbiddenMods, 1); i++)
                    {
                        p.ForbiddenModIds.Add(S(ProtocolInfo.MaxModIdLength, "IntroSkip"));
                    }

                    if (p.Selection != null)
                    {
                        for (int i = 0; i < N(LevelSelection.MaxRequiredCapabilities, 2); i++)
                        {
                            p.Selection.RequiredCapabilities.Add(S(LevelSelection.MaxCapabilityLength, i == 0 ? "Chroma" : "Noodle Extensions"));
                        }
                    }

                    return p;
                }

                case PacketId.PlayerJoined:
                    return new PlayerJoinedPacket { Player = Player(3, max) };
                case PacketId.PlayerLeft:
                    return new PlayerLeftPacket { PlayerId = 3, Reason = PlayerLeftReason.Kicked };
                case PacketId.LeaveRoom:
                    return new LeaveRoomPacket();
                case PacketId.SetPlayerState:
                    return new SetPlayerStatePacket { IsReady = true, MapAvailability = MapAvailability.Ready };
                case PacketId.PlayerStateChanged:
                    return new PlayerStateChangedPacket { PlayerId = 5, IsReady = true, MapAvailability = MapAvailability.Downloading, ViolatesRules = true };
                case PacketId.SelectLevel:
                {
                    LevelSelection sel = Selection(max);
                    for (int i = 0; i < N(LevelSelection.MaxRequiredCapabilities, 2); i++)
                    {
                        sel.RequiredCapabilities.Add(S(LevelSelection.MaxCapabilityLength, i == 0 ? "Chroma" : "Vivify"));
                    }

                    return new SelectLevelPacket { Selection = sel };
                }
                case PacketId.RoomSettings:
                    return new RoomSettingsPacket { Settings = Settings() };
                case PacketId.KickPlayer:
                    return new KickPlayerPacket { PlayerId = 9 };
                case PacketId.BanPlayer:
                    return new BanPlayerPacket { PlayerId = 9 };
                case PacketId.TransferHost:
                    return new TransferHostPacket { PlayerId = 9 };
                case PacketId.HostChanged:
                    return new HostChangedPacket { HostPlayerId = 9 };
                case PacketId.StartRequest:
                    return new StartRequestPacket { Force = true };
                case PacketId.LoadLevel:
                {
                    var p = new LoadLevelPacket { Selection = Selection(max), LoadDeadlineServerMs = 5000, AllowScoreSubmission = true };
                    p.ParticipantIds.AddRange(Ids(N(ProtocolInfo.MaxPlayersPerRoom, 2)));
                    return p;
                }

                case PacketId.LevelLoaded:
                    return new LevelLoadedPacket { Success = true };
                case PacketId.LevelStart:
                {
                    var p = new LevelStartPacket { StartTimeServerMs = 1_764_000_001_500 };
                    p.ParticipantIds.AddRange(Ids(N(ProtocolInfo.MaxPlayersPerRoom, 2)));
                    return p;
                }

                case PacketId.ScoreUpdate:
                    return new ScoreUpdatePacket { Score = Score() };
                case PacketId.PlayerScore:
                    return new PlayerScorePacket { PlayerId = 4, Score = Score() };
                case PacketId.LevelFinished:
                    return new LevelFinishedPacket { Result = Result(1, max) };
                case PacketId.Results:
                {
                    var p = new ResultsPacket();
                    for (int i = 0; i < N(ProtocolInfo.MaxPlayersPerRoom, 2); i++)
                    {
                        p.Results.Add(Result(i, max));
                    }

                    return p;
                }

                case PacketId.ClientMods:
                {
                    var p = new ClientModsPacket();
                    for (int i = 0; i < N(ClientModsPacket.MaxMods, 3); i++)
                    {
                        p.ModIds.Add(S(ProtocolInfo.MaxModIdLength, "Mod" + i));
                    }

                    return p;
                }

                case PacketId.RoomRules:
                {
                    var p = new RoomRulesPacket();
                    for (int i = 0; i < N(ProtocolInfo.MaxForbiddenMods, 1); i++)
                    {
                        p.ForbiddenModIds.Add(S(ProtocolInfo.MaxModIdLength, "IntroSkip"));
                    }

                    return p;
                }

                case PacketId.PoseUpdate:
                    return new PoseUpdatePacket { Pose = SamplePose() };
                case PacketId.PlayerPose:
                    return new PlayerPosePacket { PlayerId = 3, Pose = SamplePose() };
                case PacketId.Suggest:
                    return new SuggestPacket { Suggestion = new Suggestion { Level = SuggestedLevel(max), HasModifiers = true, Modifiers = ModifierFlags.NoFail, SongSpeed = SongSpeed.Faster } };
                case PacketId.PlayerSuggestion:
                    return new PlayerSuggestionPacket { PlayerId = 4, Suggestion = new Suggestion { Level = SuggestedLevel(max) } };
                case PacketId.SetAvatarLook:
                    return new SetAvatarLookPacket { Look = Look(max) };
                case PacketId.PlayerAvatarLook:
                    return new PlayerAvatarLookPacket { PlayerId = 2, Look = Look(max) };
                case PacketId.JoinRound:
                    return new JoinRoundPacket();
                case PacketId.RerollCode:
                    return new RerollCodePacket();
                case PacketId.CancelStart:
                    return new CancelStartPacket();
                case PacketId.StopRound:
                    return new StopRoundPacket();
                case PacketId.RoomCodeChanged:
                    return new RoomCodeChangedPacket { RoomCode = S(ProtocolInfo.RoomCodeLength, "FGHJK") };
                case PacketId.NoteEvents:
                {
                    var p = new NoteEventsPacket();
                    for (int i = 0; i < N(NoteEventsPacket.MaxEvents, 3); i++)
                    {
                        p.Events.Add(new NoteEvent { NoteTimeSec = 1.5f + i, LineIndex = 2, LineLayer = 1, Color = 1, Result = NoteResult.GoodCut, Score = 115 });
                    }

                    return p;
                }

                case PacketId.PlayerNoteEvents:
                {
                    var p = new PlayerNoteEventsPacket { PlayerId = 3 };
                    for (int i = 0; i < N(NoteEventsPacket.MaxEvents, 2); i++)
                    {
                        p.Events.Add(new NoteEvent { NoteTimeSec = 2f + i, Result = NoteResult.Miss });
                    }

                    return p;
                }

                case PacketId.RequestMapShare:
                    return new RequestMapSharePacket { Hash = S(RequestMapSharePacket.MaxHashLength, "D265D40935983502AD6F05DDEB5417F3E37C2290") };
                case PacketId.MapShareStatus:
                    return new MapShareStatusPacket { Hash = S(RequestMapSharePacket.MaxHashLength, "D265D40935983502AD6F05DDEB5417F3E37C2290"), Available = true };
                case PacketId.UploadMapShare:
                    return new UploadMapSharePacket { Hash = S(UploadMapSharePacket.MaxHashLength, "D265"), Token = S(UploadMapSharePacket.MaxTokenLength, "tok") };
                case PacketId.MapProgress:
                    return new MapProgressPacket { Percent = 42 };
                case PacketId.PlayerMapProgress:
                    return new PlayerMapProgressPacket { PlayerId = 2, Percent = 77 };
                case PacketId.SetPlayerOptions:
                    return new SetPlayerOptionsPacket { Options = new PlayerOptions { HasDifficulty = true, Difficulty = Difficulty.Hard, HasModifiers = true, Modifiers = ModifierFlags.NoFail } };
                case PacketId.PlayerOptions:
                    return new PlayerOptionsPacket { PlayerId = 4, Options = new PlayerOptions { HasDifficulty = true, Difficulty = Difficulty.Expert } };
                case PacketId.PickerChanged:
                    return new PickerChangedPacket { PlayerId = 5 };
                case PacketId.PlayerPings:
                {
                    var p = new PlayerPingsPacket();
                    for (int i = 0; i < N(ProtocolInfo.MaxPlayersPerRoom, 2); i++)
                    {
                        p.Pings.Add((i + 1, (ushort)(20 + i)));
                    }

                    return p;
                }

                case PacketId.RoomCountdown:
                    return new RoomCountdownPacket { Stage = StartStage.Countdown, EndServerMs = 123_456 };
                case PacketId.JoinVoiceChannel:
                    return new JoinVoiceChannelPacket
                    {
                        ChannelKey = VoiceChannelKey.FromLobbyCode("xc-test-lobby"),
                        DisplayName = S(ProtocolInfo.MaxPlayerNameLength, "Erik"),
                        IsMuted = max,
                    };
                case PacketId.LeaveVoiceChannel:
                    return new LeaveVoiceChannelPacket();
                case PacketId.VoiceChannelState:
                {
                    var p = new VoiceChannelStatePacket();
                    for (int i = 0; i < N(VoiceChannelStatePacket.MaxPeersPerChannel, 2); i++)
                    {
                        p.Peers.Add(new VoicePeer { PeerId = i + 1, DisplayName = S(ProtocolInfo.MaxPlayerNameLength, "Peer" + i), IsMuted = i % 2 == 1 });
                    }

                    return p;
                }

                case PacketId.VoicePeerJoined:
                    return new VoicePeerJoinedPacket { Peer = new VoicePeer { PeerId = 5, DisplayName = S(ProtocolInfo.MaxPlayerNameLength, "Alex"), IsMuted = max } };
                case PacketId.VoicePeerLeft:
                    return new VoicePeerLeftPacket { PeerId = 5 };
                case PacketId.VoiceMuteState:
                    return new VoiceMuteStatePacket { PeerId = 5, IsMuted = true };
                case PacketId.VoiceAudio:
                    return new VoiceAudioPacket { SenderId = 5, Sequence = 42, OpusFrame = new byte[max ? VoiceAudioPacket.MaxOpusFrameBytes : 64] };
                default:
                    throw new ArgumentOutOfRangeException(nameof(id), id, "Add a sample for this packet.");
            }
        }

        private static AvatarLook Look(bool max)
        {
            var look = new AvatarLook();
            for (int i = 0; i < (max ? AvatarLook.MaxEntries : 1); i++)
            {
                look.Entries.Add((0xDEADBEEF + (uint)i, new byte[max ? AvatarLook.MaxEntryBytes : 200]));
            }

            return look;
        }

        private static PlayerPose SamplePose() => new PlayerPose
        {
            Head = new[] { 0f, 1.7f, 0f, 0f, 0.38268f, 0f, 0.92388f },
            LeftHand = new[] { -0.3f, 1.2f, 0.4f, 0f, 0f, 0f, 1f },
            RightHand = new[] { 0.3f, 1.2f, 0.4f, 0.5f, 0.5f, 0.5f, 0.5f },
        };

        private static IEnumerable<int> Ids(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return 100 + i;
            }
        }

        private static RoomSettings Settings() =>
            new RoomSettings { MaxPlayers = 8, ResultsTimeoutSec = 15, AllowScoreSubmission = true, IsPublic = true, Layout = PlayerLayout.Gallery, CountdownSec = 7, SkipResults = true, SongSelection = SongPickMode.RoundRobin, PerPlayerDifficulty = true, PerPlayerModifiers = true };

        private static RoomPlayer Player(int index, bool max) => new RoomPlayer
        {
            Info = new PlayerInfo
            {
                PlayerId = index + 1,
                UserId = max ? new string(WideChar, ProtocolInfo.MaxUserIdLength) : "7656119800000000" + index,
                Name = max ? new string(WideChar, ProtocolInfo.MaxPlayerNameLength) : "Player" + index,
                Platform = Platform.Oculus,
            },
            IsReady = index % 2 == 0,
            MapAvailability = MapAvailability.Ready,
        };

        private static LevelSelection SuggestedLevel(bool max)
        {
            var level = Selection(max);
            int count = max ? LevelSelection.MaxRequiredCapabilities : 1;
            for (int i = 0; i < count; ++i)
            {
                level.RequiredCapabilities.Add(max ? new string('界', LevelSelection.MaxCapabilityLength) : "Chroma");
            }

            return level;
        }

        private static LevelSelection Selection(bool max) => new LevelSelection
        {
            Level = new LevelRef
            {
                LevelId = max ? new string(WideChar, LevelRef.MaxLevelIdLength) : "custom_level_0123456789ABCDEF0123456789ABCDEF01234567",
                Characteristic = max ? new string(WideChar, LevelRef.MaxCharacteristicLength) : "Standard",
                Difficulty = Difficulty.ExpertPlus,
            },
            SongName = max ? new string(WideChar, LevelSelection.MaxDisplayTextLength) : "Song",
            SongAuthor = max ? new string(WideChar, LevelSelection.MaxDisplayTextLength) : "Author",
            Mapper = max ? new string(WideChar, LevelSelection.MaxDisplayTextLength) : "Mapper",
            Modifiers = ModifierFlags.NoFail | ModifierFlags.GhostNotes,
            SongSpeed = SongSpeed.Faster,
        };

        private static ScoreSnapshot Score() => new ScoreSnapshot
        {
            Score = 123_456, AccuracyBasisPoints = 9_512, Combo = 321, Misses = 2, SongTimeMs = 60_000, EnergyPercent = 77,
        };

        private static PlayerResult Result(int index, bool max) => new PlayerResult
        {
            PlayerId = index + 1,
            PlayerName = max ? new string(WideChar, ProtocolInfo.MaxPlayerNameLength) : "Player" + index,
            EndReason = LevelEndReason.Cleared,
            Score = 900_000 - index,
            AccuracyBasisPoints = 9_000,
            Misses = index,
            MaxCombo = 500,
        };
    }
}
