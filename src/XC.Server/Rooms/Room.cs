#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Lobby;
using XC.Server.Configuration;
using XC.Server.Hub;

namespace XC.Server.Rooms
{
    /// <summary>
    /// One room: membership, host rights and lobby state. The round itself
    /// (loading, start, results) is handled by <see cref="RoundCoordinator"/>.
    /// </summary>
    /// <remarks>
    /// Not thread-safe. <see cref="ServerHub"/> serializes all calls with one lock.
    /// Every request method returns null on success or the error to send back.
    /// </remarks>
    internal sealed class Room
    {
        private const string GenericQuestUserId = "quest-player";

        private readonly List<RoomMember> _members = new List<RoomMember>();
        private readonly List<string> _forbiddenModIds = new List<string>();
        private readonly HashSet<string> _bannedUserIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _bannedIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _bannedFallbackNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Random _random = new Random();
        private int _pickerId;
        private long _selectedAtMs;
        private long _lastNowMs;
        private readonly XcServerOptions _options;
        private readonly IPacketSink _sink;
        private readonly ILogger _logger;

        public Room(string code, string hostKey, long nowMs, XcServerOptions options, IPacketSink sink, ILogger logger,
            RoomKind kind = RoomKind.Custom, DifficultyMask difficulties = DifficultyMask.All)
        {
            Code = code;
            VoiceToken = GenerateVoiceToken();
            Kind = kind;
            Difficulties = difficulties == DifficultyMask.None ? DifficultyMask.All : difficulties;
            HostKey = hostKey;
            EmptySinceMs = nowMs;
            _options = options;
            _sink = sink;
            _logger = logger;
            Settings = new RoomSettings { CountdownSec = (byte)Math.Max(0, Math.Min(options.StartCountdownSec, RoomSettings.MaxCountdownSec)) }
                .Clamped(options.MaxPlayersPerRoom);
            Round = new RoundCoordinator(this, options, logger);
            Start = new StartSequence(this, options, logger);
            QuickPlay = kind == RoomKind.QuickPlay ? new QuickPlayCoordinator(this, options) : null;
            if (kind == RoomKind.QuickPlay)
            {
                Settings.IsPublic = true;   // found through Quick Play and the browser
            }
        }

        /// <summary>Room code (upper case). Changes on reroll (<see cref="RoomRegistry.Reroll"/>).</summary>
        public string Code { get; private set; }

        /// <summary>Random token identifying this room's private voice channel (never changes on code reroll).</summary>
        public string VoiceToken { get; }

        /// <summary>Custom room (host) or Quick Play (run by the server).</summary>
        public RoomKind Kind { get; }

        /// <summary>Allowed difficulties (Quick Play filter).</summary>
        public DifficultyMask Difficulties { get; }

        /// <summary>Way from "Start" to loading (map downloads, lobby countdown).</summary>
        public StartSequence Start { get; }

        /// <summary>Automatic start of Quick Play rooms, null for custom rooms.</summary>
        public QuickPlayCoordinator? QuickPlay { get; }

        /// <summary>Secret that grants host rights when joining.</summary>
        public string HostKey { get; }

        /// <summary>Player id of the host, 0 if the room is empty.</summary>
        public int HostPlayerId { get; private set; }

        /// <summary>Current settings (already clamped).</summary>
        public RoomSettings Settings { get; private set; }

        /// <summary>Currently selected level, or null.</summary>
        public LevelSelection? Selection { get; private set; }

        /// <summary>Mods that must not be enabled to get ready (#5), case-insensitive.</summary>
        public IReadOnlyList<string> ForbiddenModIds => _forbiddenModIds;

        /// <summary>Round state machine.</summary>
        public RoundCoordinator Round { get; }

        /// <summary>Current phase.</summary>
        public RoomPhase Phase => Round.Phase;

        /// <summary>Members in join order (the order decides the next host).</summary>
        public IReadOnlyList<RoomMember> Members => _members;

        /// <summary>Server time since when the room is empty, or null if somebody is inside.</summary>
        public long? EmptySinceMs { get; private set; }

        /// <summary>True if the session matches a player previously banned from this room.</summary>
        public bool IsBanned(PlayerSession session, bool hasHostKey = false)
        {
            string userId = session.Info.UserId.Trim();
            bool hasUniqueUserId = HasUniqueUserId(userId);
            if (hasUniqueUserId && _bannedUserIds.Contains(userId))
            {
                return true;
            }

            if (!hasHostKey)
            {
                string normalizedIp = PlayerSession.NormalizeRemoteIp(session.RemoteIp);
                bool hasRealIp = normalizedIp.Length > 0 && !IsLoopbackIp(normalizedIp);
                if (hasRealIp && _bannedIps.Contains(normalizedIp))
                {
                    return true;
                }
            }

            if (!hasUniqueUserId && _bannedFallbackNames.Contains(session.Info.Name))
            {
                return true;
            }

            return false;
        }

        /// <summary>Adds a player. The first player, or whoever presents the host key, becomes host.</summary>
        public ErrorCode? Join(PlayerSession session, string hostKey, long nowMs)
        {
            bool hasHostKey = hostKey.Length > 0 && ConstantTimeEquals(hostKey, HostKey);
            if (IsBanned(session, hasHostKey))
            {
                return ErrorCode.Banned;
            }

            if (_members.Count >= Settings.MaxPlayers)
            {
                return ErrorCode.RoomFull;
            }

            var member = new RoomMember(session);
            _members.Add(member);
            session.RoomCode = Code;
            EmptySinceMs = null;

            bool becomesHost = Kind == RoomKind.Custom && (HostPlayerId == 0 || hasHostKey);

            Broadcast(new PlayerJoinedPacket { Player = member.ToRoomPlayer() }, exceptPlayerId: member.PlayerId);
            if (becomesHost)
            {
                // The joiner learns the host from the snapshot below, the others from HostChanged.
                HostPlayerId = member.PlayerId;
                Broadcast(new HostChangedPacket { HostPlayerId = HostPlayerId }, exceptPlayerId: member.PlayerId);
            }

            _sink.Send(member.PlayerId, BuildState());
            Round.SendRosterTo(member.PlayerId);

            // Avatar looks in both directions (they are not part of RoomState).
            foreach (RoomMember other in _members.Where(m => m != member && m.Session.AvatarLook != null))
            {
                _sink.Send(member.PlayerId, new PlayerAvatarLookPacket { PlayerId = other.PlayerId, Look = other.Session.AvatarLook! });
            }

            if (session.AvatarLook != null)
            {
                Broadcast(new PlayerAvatarLookPacket { PlayerId = member.PlayerId, Look = session.AvatarLook }, exceptPlayerId: member.PlayerId);
            }

            // Per-player options of the others (not part of RoomState either).
            foreach (RoomMember other in _members.Where(m => m != member && !m.Options.IsEmpty))
            {
                _sink.Send(member.PlayerId, new PlayerOptionsPacket { PlayerId = other.PlayerId, Options = other.Options });
            }

            // RoomState has no suggestions; the joiner gets the current ones separately.
            foreach (RoomMember other in _members.Where(m => m != member && !m.Suggestion.IsEmpty))
            {
                _sink.Send(member.PlayerId, new PlayerSuggestionPacket { PlayerId = other.PlayerId, Suggestion = other.Suggestion });
            }
            _logger.LogInformation("Room {Code}: player {PlayerId} joined ({Count}/{Max}).", Code, member.PlayerId, _members.Count, Settings.MaxPlayers);
            return null;
        }

        /// <summary>Removes a player (leave, kick or disconnect) and fixes host and round state.</summary>
        public void Remove(int playerId, PlayerLeftReason reason, long nowMs)
        {
            RoomMember? member = Find(playerId);
            if (member == null)
            {
                return;
            }

            bool wasPicker = PickerPlayerId == playerId;
            _members.Remove(member);
            member.Session.RoomCode = null;
            Broadcast(new PlayerLeftPacket { PlayerId = playerId, Reason = reason });
            _logger.LogInformation("Room {Code}: player {PlayerId} left ({Reason}).", Code, playerId, reason);

            Round.OnPlayerRemoved(playerId, nowMs);

            if (_members.Count == 0)
            {
                HostPlayerId = 0;
                EmptySinceMs = nowMs;
            }
            else if (HostPlayerId == playerId)
            {
                SetHost(_members[0].PlayerId);
            }

            QuickPlay?.Tick(nowMs);
            Start.Tick(nowMs);
            if (wasPicker && _members.Count > 0)
            {
                Broadcast(new PickerChangedPacket { PlayerId = PickerPlayerId });
            }
        }

        /// <summary>Handles a player's ready/availability wish.</summary>
        public ErrorCode? SetPlayerState(int playerId, bool wantsReady, MapAvailability availability)
        {
            RoomMember member = Find(playerId) ?? throw new InvalidOperationException("Member not in room.");
            bool lockedInCountdown = member.IsReady && Start.Stage == StartStage.Countdown;
            if (lockedInCountdown && (!wantsReady || availability != MapAvailability.Ready))
            {
                // The final countdown cannot be stopped by unready or dropping availability.
                BroadcastPlayerState(member);
                return ErrorCode.InvalidState;
            }

            if (member.MapAvailability != availability)
            {
                _logger.LogInformation("Room {Code}: player {PlayerId} map {Availability} during {Stage}.",
                    Code, playerId, availability, Start.Stage);
            }
            member.MapAvailability = availability;

            ErrorCode? error = null;
            if (wantsReady && Violates(member))
            {
                error = ErrorCode.ForbiddenMods;
            }
            else if (wantsReady && Phase != RoomPhase.Lobby)
            {
                error = ErrorCode.InvalidState;
            }
            else if (Kind == RoomKind.QuickPlay && Selection == null)
            {
                // Quick Play: "ready" means "start when you like"; the level is picked later.
            }
            else if (wantsReady && Selection == null)
            {
                error = ErrorCode.NoLevelSelected;
            }
            else if (wantsReady && availability != MapAvailability.Ready && availability != MapAvailability.NeedsDownload && Kind == RoomKind.Custom)
            {
                error = ErrorCode.MapNotReady;
            }

            // A refused ready request still updates the availability.
            member.IsReady = wantsReady && error == null
                && !(Kind == RoomKind.QuickPlay && availability is MapAvailability.MissingMods or MapAvailability.Unavailable);
            if (!member.IsReady && Kind == RoomKind.QuickPlay && Start.Stage == StartStage.WaitingForMaps)
            {
                Start.RemoveCandidate(playerId);
            }

            BroadcastPlayerState(member);
            return error;
        }

        /// <summary>Host selects a level; resets everybody's ready state and availability.</summary>
        public ErrorCode? SelectLevel(int playerId, LevelSelection selection, long nowMs = 0)
        {
            ErrorCode? error = RequirePickerInLobby(playerId) ?? (Start.IsActive ? ErrorCode.InvalidState : (ErrorCode?)null);
            if (error != null)
            {
                return error;
            }

            _lastNowMs = Math.Max(_lastNowMs, nowMs);
            ApplySelection(selection, resetReady: true);
            _selectedAtMs = nowMs > 0 ? nowMs : _lastNowMs;
            _logger.LogInformation("Room {Code}: level {LevelId} ({Difficulty}) selected.", Code, selection.Level.LevelId, selection.Level.Difficulty);
            return null;
        }

        /// <summary>Clears the current level selection (Quick Play between rounds).</summary>
        public void ClearSelection() => Selection = null;

        /// <summary>A player suggests a level and/or modifiers to the host (lobby only).</summary>
        public ErrorCode? Suggest(int playerId, Suggestion suggestion, long nowMs = 0)
        {
            if (Phase != RoomPhase.Lobby)
            {
                return ErrorCode.InvalidState;
            }

            _lastNowMs = Math.Max(_lastNowMs, nowMs);
            if (Kind == RoomKind.QuickPlay && suggestion.Level != null && !Difficulties.Contains(suggestion.Level.Level.Difficulty))
            {
                return ErrorCode.InvalidState;   // outside the room's difficulty filter
            }

            RoomMember member = Find(playerId) ?? throw new InvalidOperationException("Member not in room.");
            bool newLevel = suggestion.Level?.Level.Characteristic != member.Suggestion.Level?.Level.Characteristic
                || suggestion.Level?.Level.LevelId != member.Suggestion.Level?.Level.LevelId
                || suggestion.Level?.Level.Difficulty != member.Suggestion.Level?.Level.Difficulty;
            if (newLevel)
            {
                member.SuggestedAtMs = nowMs;
            }

            member.Suggestion = suggestion;
            Broadcast(new PlayerSuggestionPacket { PlayerId = playerId, Suggestion = suggestion });
            return null;
        }

        /// <summary>Relays a player's map download progress to the others (fire-and-forget).</summary>
        public ErrorCode? RelayMapProgress(int playerId, byte percent)
        {
            // Log bounded milestones for diagnosing stalled transfers without a headset log.
            var member = Find(playerId);
            int milestone = percent >= 100 ? 100 : percent >= 99 ? 99 : percent / 25 * 25;
            if (member != null && milestone > member.DownloadMilestone)
            {
                member.DownloadMilestone = milestone;
                _logger.LogInformation("Room {Code}: player {PlayerId} map progress {Percent}% during {Stage}.",
                    Code, playerId, milestone, Start.Stage);
            }

            Broadcast(new PlayerMapProgressPacket { PlayerId = playerId, Percent = (byte)Math.Min((int)percent, 100) }, exceptPlayerId: playerId);
            return null;
        }

        /// <summary>A player's own difficulty/modifiers; relayed to everybody (spectators need them).</summary>
        public ErrorCode? SetPlayerOptions(int playerId, PlayerOptions options)
        {
            RoomMember member = Find(playerId) ?? throw new InvalidOperationException("Member not in room.");
            member.Options = options;
            Broadcast(new PlayerOptionsPacket { PlayerId = playerId, Options = options });
            return null;
        }

        /// <summary>Clears all suggestions (after a round, like the vanilla lobby).</summary>
        public void ClearSuggestions()
        {
            foreach (RoomMember member in _members.Where(m => !m.Suggestion.IsEmpty))
            {
                member.Suggestion = new Suggestion();
                Broadcast(new PlayerSuggestionPacket { PlayerId = member.PlayerId, Suggestion = member.Suggestion });
            }
        }

        /// <summary>Host sets the forbidden mods (#5). Violating players lose their ready state.</summary>
        public ErrorCode? UpdateRules(int playerId, IEnumerable<string> forbiddenModIds)
        {
            ErrorCode? error = RequireHostInLobby(playerId);
            if (error != null)
            {
                return error;
            }

            _forbiddenModIds.Clear();
            _forbiddenModIds.AddRange(forbiddenModIds.Select(id => id.Trim()).Where(id => id.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(ProtocolInfo.MaxForbiddenMods));

            var rules = new RoomRulesPacket();
            rules.ForbiddenModIds.AddRange(_forbiddenModIds);
            Broadcast(rules);
            ReevaluateRules();
            _logger.LogInformation("Room {Code}: rules changed ({Count} forbidden mod(s)).", Code, _forbiddenModIds.Count);
            return null;
        }

        /// <summary>Re-checks every member after the rules or a mod list changed.</summary>
        public void ReevaluateRules()
        {
            foreach (RoomMember member in _members)
            {
                if (Violates(member))
                {
                    member.IsReady = false;
                }

                BroadcastPlayerState(member);
            }
        }

        /// <summary>The forbidden mods a member has enabled (empty if none).</summary>
        public List<string> ForbiddenModsOf(RoomMember member) =>
            _forbiddenModIds.Where(id => member.Session.ModIds.Contains(id)).ToList();

        /// <summary>Host changes the room settings; values are clamped.</summary>
        public ErrorCode? UpdateSettings(int playerId, RoomSettings requested)
        {
            ErrorCode? error = RequireHostInLobby(playerId);
            if (error != null)
            {
                return error;
            }

            SongPickMode previousMode = Settings.SongSelection;
            int previousPicker = PickerPlayerId;
            Settings = requested.Clamped(_options.MaxPlayersPerRoom);
            if (Settings.SongSelection != previousMode)
            {
                _pickerId = HostPlayerId;   // a new mode starts with the host
            }

            // Never drop below the current player count; nobody gets thrown out by a setting.
            if (Settings.MaxPlayers < _members.Count)
            {
                Settings.MaxPlayers = (byte)_members.Count;
            }

            Broadcast(new RoomSettingsPacket { Settings = Settings });
            if (PickerPlayerId != previousPicker)
            {
                Broadcast(new PickerChangedPacket { PlayerId = PickerPlayerId });
            }

            return null;
        }

        /// <summary>Host removes another player.</summary>
        public ErrorCode? Kick(int playerId, int targetId, long nowMs)
        {
            if (playerId != HostPlayerId)
            {
                return ErrorCode.NotHost;
            }

            if (targetId == playerId || Find(targetId) == null)
            {
                return ErrorCode.PlayerNotFound;
            }

            _sink.Send(targetId, new ErrorPacket { Code = ErrorCode.Kicked, Message = "You were kicked by the host." });
            Remove(targetId, PlayerLeftReason.Kicked, nowMs);
            return null;
        }

        /// <summary>Host bans another player from this room so they cannot rejoin.</summary>
        public ErrorCode? Ban(int playerId, int targetId, long nowMs)
        {
            if (playerId != HostPlayerId)
            {
                return ErrorCode.NotHost;
            }

            RoomMember? target = Find(targetId);
            if (targetId == playerId || target == null)
            {
                return ErrorCode.PlayerNotFound;
            }

            RecordBan(target.Session);
            _logger.LogInformation("Room {Code}: host {HostId} banned player {TargetId} ({TargetName}).",
                Code, playerId, targetId, target.Session.Info.Name);
            _sink.Send(targetId, new ErrorPacket
            {
                Code = ErrorCode.Banned,
                Message = "You were banned from this lobby by the host.",
                IsFatal = false,
            });
            Remove(targetId, PlayerLeftReason.Banned, nowMs);
            return null;
        }

        /// <summary>
        /// Player who chooses the level: the host, or in RoundRobin/RandomPlayer the player whose
        /// turn it is (the host may always choose too). 0 in Quick Play.
        /// </summary>
        public int PickerPlayerId => Settings.SongSelection == SongPickMode.RoundRobin || Settings.SongSelection == SongPickMode.RandomPlayer
            ? (Find(_pickerId) != null ? _pickerId : HostPlayerId)
            : HostPlayerId;

        /// <summary>After a round: the next player picks (RoundRobin in join order, RandomPlayer at random).</summary>
        public void AdvancePicker()
        {
            if (_members.Count == 0 || PickerPlayerId == 0)
            {
                return;
            }

            int previous = PickerPlayerId;
            if (Settings.SongSelection == SongPickMode.RoundRobin)
            {
                int index = _members.FindIndex(m => m.PlayerId == previous);
                _pickerId = _members[(index + 1) % _members.Count].PlayerId;
            }
            else if (Settings.SongSelection == SongPickMode.RandomPlayer)
            {
                _pickerId = _members[_random.Next(_members.Count)].PlayerId;
            }

            if (PickerPlayerId != previous)
            {
                Broadcast(new PickerChangedPacket { PlayerId = PickerPlayerId });
                _logger.LogInformation("Room {Code}: player {PlayerId} picks the next level.", Code, PickerPlayerId);
            }
        }

        /// <summary>
        /// Vote mode: the level most players suggested (the host's current choice counts as one
        /// vote; ties go to the earliest). Null if nobody suggested anything.
        /// </summary>
        private LevelSelection? VoteWinner()
        {
            var votes = _members.Where(m => m.Suggestion.Level != null && m.PlayerId != HostPlayerId)
                .Select(m => (Level: m.Suggestion.Level!, At: m.SuggestedAtMs)).ToList();
            if (votes.Count == 0)
            {
                return null;
            }

            if (Selection != null)
            {
                votes.Add((Selection, _selectedAtMs));
            }

            return votes
                .GroupBy(v => (v.Level.Level.LevelId, v.Level.Level.Characteristic, v.Level.Level.Difficulty))
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Min(v => v.At))
                .First().OrderBy(v => v.At).First().Level;
        }

        /// <summary>A host who reconnected (same user) gets host rights back.</summary>
        public void ReclaimHost(int playerId)
        {
            if (Kind == RoomKind.Custom && Find(playerId) != null && HostPlayerId != playerId)
            {
                SetHost(playerId);
                _logger.LogInformation("Room {Code}: player {PlayerId} is host again after reconnecting.", Code, playerId);
            }
        }

        /// <summary>Host passes host rights to another player.</summary>
        public ErrorCode? TransferHost(int playerId, int targetId)
        {
            if (playerId != HostPlayerId)
            {
                return ErrorCode.NotHost;
            }

            if (Find(targetId) == null)
            {
                return ErrorCode.PlayerNotFound;
            }

            SetHost(targetId);
            return null;
        }

        /// <summary>Host starts a round (optionally forced, feature #1).</summary>
        public ErrorCode? RequestStart(int playerId, bool force, long nowMs)
        {
            _lastNowMs = nowMs;
            ErrorCode? error = RequireHostInLobby(playerId);
            if (error != null)
            {
                return error;
            }

            if (Selection == null)
            {
                return ErrorCode.NoLevelSelected;
            }

            if (Start.IsActive)
            {
                return ErrorCode.InvalidState;
            }

            // Force start (#1, vanilla "Start"): everybody without forbidden mods takes part;
            // players without the map get MapWaitSec to download it. Validate before mutating
            // the room's selection in Vote mode so a rejected start leaves the lobby untouched.
            List<RoomMember> candidates = force ? _members.Where(m => !Violates(m)).ToList() : _members.ToList();
            if (!force && candidates.Any(m => !m.IsReady))
            {
                return ErrorCode.NotAllReady;
            }

            if (candidates.Count == 0)
            {
                return ErrorCode.MapNotReady;
            }

            LevelSelection? voteWinner = Settings.SongSelection == SongPickMode.Vote ? VoteWinner() : null;
            bool switchingToVoteWinner = voteWinner != null && !IsSameLevel(voteWinner, Selection);
            if (!switchingToVoteWinner && candidates.All(m => m.MapAvailability == MapAvailability.Unavailable || m.MapAvailability == MapAvailability.MissingMods))
            {
                return ErrorCode.MapNotReady;
            }

            if (switchingToVoteWinner && voteWinner != null)
            {
                ApplySelection(new LevelSelection
                {
                    Level = voteWinner.Level,
                    SongName = voteWinner.SongName,
                    SongAuthor = voteWinner.SongAuthor,
                    Mapper = voteWinner.Mapper,
                    Modifiers = Selection.Modifiers,
                    SongSpeed = Selection.SongSpeed,
                    RequiredCapabilities = new List<string>(voteWinner.RequiredCapabilities),
                }, resetReady: false);
                _logger.LogInformation("Room {Code}: vote picked {LevelId}.", Code, voteWinner.Level.LevelId);
            }

            Start.Begin(candidates.Select(m => m.PlayerId), nowMs);
            return null;
        }

        /// <summary>Host cancels a pending start sequence (map download wait or lobby countdown).</summary>
        public ErrorCode? CancelStart(int playerId)
        {
            ErrorCode? error = RequireHostInLobby(playerId);
            if (error != null)
            {
                return error;
            }

            if (!Start.IsActive)
            {
                return ErrorCode.InvalidState;
            }

            Start.Cancel("cancelled by host");
            return null;
        }

        /// <summary>Host ends a loading or running round for all players and returns everyone to the lobby.</summary>
        public ErrorCode? StopRound(int playerId)
        {
            if (playerId != HostPlayerId)
            {
                return ErrorCode.NotHost;
            }

            if (Phase == RoomPhase.Lobby)
            {
                return ErrorCode.InvalidState;
            }

            Round.AbortByHost();
            return null;
        }

        /// <summary>Sends everybody the round-trip times of all members (player list).</summary>
        public void BroadcastPings()
        {
            var pings = new PlayerPingsPacket();
            foreach (RoomMember member in _members)
            {
                int? roundTripMs = _sink.GetRoundTripMs(member.PlayerId);
                if (roundTripMs != null)
                {
                    pings.Pings.Add((member.PlayerId, (ushort)Math.Min(ushort.MaxValue, Math.Max(0, roundTripMs.Value))));
                }
            }

            if (pings.Pings.Count > 0)
            {
                Broadcast(pings);
            }
        }

        /// <summary>Called periodically for timeouts.</summary>
        public void Tick(long nowMs)
        {
            _lastNowMs = nowMs;
            Round.Tick(nowMs);
            QuickPlay?.Tick(nowMs);
            Start.Tick(nowMs);
        }

        /// <summary>Sets the level (host or Quick Play) and tells everybody.</summary>
        /// <param name="selection">The level.</param>
        /// <param name="resetReady">Custom rooms: everybody has to confirm again. Quick Play keeps "ready".</param>
        public void ApplySelection(LevelSelection selection, bool resetReady)
        {
            Selection = selection;
            Broadcast(new SelectLevelPacket { Selection = selection });
            foreach (RoomMember member in _members)
            {
                member.IsReady = member.IsReady && !resetReady;
                member.MapAvailability = MapAvailability.Unknown;
                member.DownloadMilestone = -1;
                BroadcastPlayerState(member);
            }
        }

        /// <summary>Starts a round with the given members (Quick Play countdown end).</summary>
        public void StartRound(List<int> participantIds, long nowMs)
        {
            if (Selection != null && participantIds.Count > 0)
            {
                Round.Start(Selection, participantIds, nowMs);
            }
        }

        /// <summary>True if the member has a forbidden mod enabled.</summary>
        public bool ViolatesRules(RoomMember member) => Violates(member);

        /// <summary>Gives the room a new code (registry only) and tells everybody.</summary>
        internal void ChangeCode(string code)
        {
            Code = code;
            foreach (RoomMember member in _members)
            {
                member.Session.RoomCode = code;
            }

            Broadcast(new RoomCodeChangedPacket { RoomCode = code });
            _logger.LogInformation("Room got the new code {Code}.", code);
        }

        /// <summary>Display name for the room browser (no user ids).</summary>
        public string DisplayName => Kind == RoomKind.QuickPlay
            ? "Quick Play"
            : (_members.FirstOrDefault(m => m.PlayerId == HostPlayerId)?.Session.Info.Name ?? "Empty") + "'s room";

        /// <summary>Finds a member by player id.</summary>
        public RoomMember? Find(int playerId) => _members.FirstOrDefault(m => m.PlayerId == playerId);

        /// <summary>Relays a player's head/hand pose to everybody else (avatars, Phase 5).</summary>
        public ErrorCode? RelayPose(int playerId, PlayerPose pose)
        {
            if (!pose.IsValid())
            {
                return ErrorCode.InvalidPacket;
            }

            Broadcast(new XC.Protocol.Packets.Gameplay.PlayerPosePacket { PlayerId = playerId, Pose = pose }, exceptPlayerId: playerId);
            return null;
        }

        /// <summary>Sends a packet to one member.</summary>
        public void SendTo(int playerId, IXcPacket packet) => _sink.Send(playerId, packet);

        /// <summary>Sends a packet to every member except <paramref name="exceptPlayerId"/>.</summary>
        public void Broadcast(IXcPacket packet, int exceptPlayerId = 0)
        {
            foreach (RoomMember member in _members)
            {
                if (member.PlayerId != exceptPlayerId)
                {
                    _sink.Send(member.PlayerId, packet);
                }
            }
        }

        /// <summary>Clears every ready flag (after a round) and tells everybody.</summary>
        public void ResetReadyStates()
        {
            foreach (RoomMember member in _members.Where(m => m.IsReady))
            {
                member.IsReady = false;
                BroadcastPlayerState(member);
            }
        }

        /// <summary>Builds the full snapshot sent to joining players.</summary>
        public RoomStatePacket BuildState()
        {
            var state = new RoomStatePacket
            {
                RoomCode = Code,
                Phase = Phase,
                HostPlayerId = HostPlayerId,
                Settings = Settings,
                Selection = Selection,
                RoundStartTimeServerMs = Round.StartTimeServerMs,
                Kind = Kind,
                Difficulties = Difficulties,
                StartStage = Start.Stage,
                CountdownEndServerMs = Start.EndServerMs,
                PickerPlayerId = PickerPlayerId,
                VoiceToken = VoiceToken,
            };
            state.Players.AddRange(_members.Select(m => m.ToRoomPlayer()));
            state.ForbiddenModIds.AddRange(_forbiddenModIds);
            state.RuleViolatorIds.AddRange(_members.Where(Violates).Select(m => m.PlayerId));
            return state;
        }

        private void RecordBan(PlayerSession session)
        {
            bool recordedIdentity = false;
            string userId = session.Info.UserId.Trim();
            if (HasUniqueUserId(userId))
            {
                _bannedUserIds.Add(userId);
                recordedIdentity = true;
            }

            string normalizedIp = PlayerSession.NormalizeRemoteIp(session.RemoteIp);
            bool sharedWithAnotherMember = normalizedIp.Length > 0
                && _members.Any(m => m.PlayerId != session.SessionId
                    && string.Equals(PlayerSession.NormalizeRemoteIp(m.Session.RemoteIp), normalizedIp, StringComparison.OrdinalIgnoreCase));
            if (normalizedIp.Length > 0 && !IsLoopbackIp(normalizedIp) && !sharedWithAnotherMember)
            {
                _bannedIps.Add(normalizedIp);
                recordedIdentity = true;
            }

            if (!recordedIdentity && !string.IsNullOrWhiteSpace(session.Info.Name))
            {
                _bannedFallbackNames.Add(session.Info.Name);
            }
        }

        private static bool HasUniqueUserId(string userId) =>
            userId.Length > 0 && !string.Equals(userId, GenericQuestUserId, StringComparison.OrdinalIgnoreCase);

        private static bool IsLoopbackIp(string normalizedIp)
        {
            if (normalizedIp.Length == 0)
            {
                return false;
            }

            if (string.Equals(normalizedIp, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return IPAddress.TryParse(normalizedIp, out IPAddress? parsed) && IPAddress.IsLoopback(parsed);
        }

        private static string GenerateVoiceToken()
        {
            byte[] bytes = new byte[24];
            RandomNumberGenerator.Fill(bytes);
            return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        private static bool IsSameLevel(LevelSelection a, LevelSelection b) =>
            string.Equals(a.Level.LevelId, b.Level.LevelId, StringComparison.Ordinal)
            && string.Equals(a.Level.Characteristic, b.Level.Characteristic, StringComparison.Ordinal)
            && a.Level.Difficulty == b.Level.Difficulty;

        private static bool ConstantTimeEquals(string a, string b) =>
            CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

        private bool Violates(RoomMember member) => _forbiddenModIds.Any(id => member.Session.ModIds.Contains(id));

        private ErrorCode? RequirePickerInLobby(int playerId)
        {
            if (playerId != PickerPlayerId && playerId != HostPlayerId)
            {
                return ErrorCode.NotHost;
            }

            return Phase == RoomPhase.Lobby ? (ErrorCode?)null : ErrorCode.InvalidState;
        }

        private ErrorCode? RequireHostInLobby(int playerId)
        {
            if (playerId != HostPlayerId)
            {
                return ErrorCode.NotHost;
            }

            return Phase == RoomPhase.Lobby ? (ErrorCode?)null : ErrorCode.InvalidState;
        }

        private void SetHost(int playerId)
        {
            HostPlayerId = playerId;
            Broadcast(new HostChangedPacket { HostPlayerId = playerId });
        }

        private void BroadcastPlayerState(RoomMember member)
        {
            Broadcast(new PlayerStateChangedPacket
            {
                PlayerId = member.PlayerId,
                IsReady = member.IsReady,
                MapAvailability = member.MapAvailability,
                ViolatesRules = Violates(member),
            });
        }
    }
}
