#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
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
        private readonly List<RoomMember> _members = new List<RoomMember>();
        private readonly XcServerOptions _options;
        private readonly IPacketSink _sink;
        private readonly ILogger _logger;

        public Room(string code, string hostKey, long nowMs, XcServerOptions options, IPacketSink sink, ILogger logger)
        {
            Code = code;
            HostKey = hostKey;
            EmptySinceMs = nowMs;
            _options = options;
            _sink = sink;
            _logger = logger;
            Settings = new RoomSettings().Clamped(options.MaxPlayersPerRoom);
            Round = new RoundCoordinator(this, options, logger);
        }

        /// <summary>Room code (upper case).</summary>
        public string Code { get; }

        /// <summary>Secret that grants host rights when joining.</summary>
        public string HostKey { get; }

        /// <summary>Player id of the host, 0 if the room is empty.</summary>
        public int HostPlayerId { get; private set; }

        /// <summary>Current settings (already clamped).</summary>
        public RoomSettings Settings { get; private set; }

        /// <summary>Currently selected level, or null.</summary>
        public LevelSelection? Selection { get; private set; }

        /// <summary>Round state machine.</summary>
        public RoundCoordinator Round { get; }

        /// <summary>Current phase.</summary>
        public RoomPhase Phase => Round.Phase;

        /// <summary>Members in join order (the order decides the next host).</summary>
        public IReadOnlyList<RoomMember> Members => _members;

        /// <summary>Server time since when the room is empty, or null if somebody is inside.</summary>
        public long? EmptySinceMs { get; private set; }

        /// <summary>Adds a player. The first player, or whoever presents the host key, becomes host.</summary>
        public ErrorCode? Join(PlayerSession session, string hostKey, long nowMs)
        {
            if (_members.Count >= Settings.MaxPlayers)
            {
                return ErrorCode.RoomFull;
            }

            var member = new RoomMember(session);
            _members.Add(member);
            session.RoomCode = Code;
            EmptySinceMs = null;

            bool hasHostKey = hostKey.Length > 0 && string.Equals(hostKey, HostKey, StringComparison.Ordinal);
            bool becomesHost = HostPlayerId == 0 || hasHostKey;

            Broadcast(new PlayerJoinedPacket { Player = member.ToRoomPlayer() }, exceptPlayerId: member.PlayerId);
            if (becomesHost)
            {
                // The joiner learns the host from the snapshot below, the others from HostChanged.
                HostPlayerId = member.PlayerId;
                Broadcast(new HostChangedPacket { HostPlayerId = HostPlayerId }, exceptPlayerId: member.PlayerId);
            }

            _sink.Send(member.PlayerId, BuildState());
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
        }

        /// <summary>Handles a player's ready/availability wish.</summary>
        public ErrorCode? SetPlayerState(int playerId, bool wantsReady, MapAvailability availability)
        {
            RoomMember member = Find(playerId) ?? throw new InvalidOperationException("Member not in room.");
            member.MapAvailability = availability;

            ErrorCode? error = null;
            if (wantsReady && Phase != RoomPhase.Lobby)
            {
                error = ErrorCode.InvalidState;
            }
            else if (wantsReady && Selection == null)
            {
                error = ErrorCode.NoLevelSelected;
            }
            else if (wantsReady && availability != MapAvailability.Ready)
            {
                error = ErrorCode.MapNotReady;
            }

            // A refused ready request still updates the availability.
            member.IsReady = wantsReady && error == null;
            BroadcastPlayerState(member);
            return error;
        }

        /// <summary>Host selects a level; resets everybody's ready state and availability.</summary>
        public ErrorCode? SelectLevel(int playerId, LevelSelection selection)
        {
            ErrorCode? error = RequireHostInLobby(playerId);
            if (error != null)
            {
                return error;
            }

            Selection = selection;
            Broadcast(new SelectLevelPacket { Selection = selection });
            foreach (RoomMember member in _members)
            {
                member.IsReady = false;
                member.MapAvailability = MapAvailability.Unknown;
                BroadcastPlayerState(member);
            }

            _logger.LogInformation("Room {Code}: level {LevelId} ({Difficulty}) selected.", Code, selection.Level.LevelId, selection.Level.Difficulty);
            return null;
        }

        /// <summary>Host changes the room settings; values are clamped.</summary>
        public ErrorCode? UpdateSettings(int playerId, RoomSettings requested)
        {
            ErrorCode? error = RequireHostInLobby(playerId);
            if (error != null)
            {
                return error;
            }

            Settings = requested.Clamped(_options.MaxPlayersPerRoom);

            // Never drop below the current player count; nobody gets thrown out by a setting.
            if (Settings.MaxPlayers < _members.Count)
            {
                Settings.MaxPlayers = (byte)_members.Count;
            }

            Broadcast(new RoomSettingsPacket { Settings = Settings });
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
            ErrorCode? error = RequireHostInLobby(playerId);
            if (error != null)
            {
                return error;
            }

            if (Selection == null)
            {
                return ErrorCode.NoLevelSelected;
            }

            List<RoomMember> participants = force
                ? _members.Where(m => m.MapAvailability == MapAvailability.Ready).ToList()
                : _members.ToList();

            if (!force && participants.Any(m => !m.IsReady))
            {
                return ErrorCode.NotAllReady;
            }

            if (participants.Count == 0)
            {
                return ErrorCode.MapNotReady;
            }

            Round.Start(Selection, participants.Select(m => m.PlayerId).ToList(), nowMs);
            return null;
        }

        /// <summary>Called periodically for timeouts.</summary>
        public void Tick(long nowMs) => Round.Tick(nowMs);

        /// <summary>Finds a member by player id.</summary>
        public RoomMember? Find(int playerId) => _members.FirstOrDefault(m => m.PlayerId == playerId);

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
            };
            state.Players.AddRange(_members.Select(m => m.ToRoomPlayer()));
            return state;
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
            });
        }
    }
}
