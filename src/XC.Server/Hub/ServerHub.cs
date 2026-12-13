#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using XC.Protocol.Packets.Voice;
using XC.Server.Configuration;
using XC.Server.Rooms;
using XC.Server.Security;
using XC.Server.Time;
using XC.Server.Voice;

namespace XC.Server.Hub
{
    /// <summary>
    /// Central game logic entry point: sessions, handshake, packet routing, rooms.
    /// </summary>
    /// <remarks>
    /// The UDP poll thread and HTTP request threads both call into the hub, so
    /// every public method takes one lock. Traffic is small (friends' rooms), so a
    /// single lock is simpler and safer than fine-grained locking.
    /// </remarks>
    public sealed class ServerHub
    {
        private const int MaxInvalidPacketsBeforeDisconnect = 20;
        private const int RateLimitNoticeIntervalMs = 5000;
        private const int MillisecondsPerSecond = 1000;
        private const int MinVoiceHeartbeatTimeoutSec = 30;
        private const string DefaultPlayerName = "Player";

        private readonly object _gate = new object();
        private readonly Dictionary<int, PlayerSession> _sessions = new Dictionary<int, PlayerSession>();
        private readonly XcServerOptions _options;
        private readonly IServerClock _clock;
        private readonly IPacketSink _sink;
        private readonly ILogger<ServerHub> _logger;
        private readonly RoomRegistry _rooms;
        private readonly VoiceChannelRegistry _voice;
        private readonly Sharing.MapShareStore _maps;

        // Host rights of replaced sessions, by user id (see ReplaceOlderSessionsOf).
        private const long ReconnectHostGraceMs = 60_000;
        private readonly Dictionary<string, (string RoomCode, long UntilMs)> _reconnectHosts = new Dictionary<string, (string, long)>();

        /// <summary>Creates the hub; called by DI.</summary>
        public ServerHub(IOptions<XcServerOptions> options, IServerClock clock, IPacketSink sink, ILoggerFactory loggerFactory)
        {
            _options = options.Value;
            _clock = clock;
            _sink = sink;
            _logger = loggerFactory.CreateLogger<ServerHub>();
            _rooms = new RoomRegistry(_options, sink, loggerFactory);
            _voice = new VoiceChannelRegistry(_options, sink, loggerFactory);
            const long Mb = 1024L * 1024;
            _maps = new Sharing.MapShareStore(_options.MaxSharedMapMb * Mb, _options.SharedMapCacheMb * Mb,
                _options.SharedMapLifetimeMin * 60_000L, _options.MapShareUploadTimeoutSec * 1000L);
        }

        /// <summary>Server build version reported to clients.</summary>
        public static string ServerVersion { get; } =
            typeof(ServerHub).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

        /// <summary>A transport connection was established.</summary>
        public void OnConnected(int sessionId, string remoteIp = "")
        {
            lock (_gate)
            {
                long nowMs = _clock.NowMs;
                var limiter = new TokenBucket(_options.PacketBurst, _options.PacketsPerSecond, nowMs);
                var voiceLimiter = new TokenBucket(_options.VoicePacketBurst, _options.VoicePacketsPerSecond, nowMs);
                _sessions[sessionId] = new PlayerSession(sessionId, nowMs, limiter, voiceLimiter, remoteIp);
                _logger.LogDebug("Session {SessionId} connected.", sessionId);
            }
        }

        /// <summary>A transport connection was closed.</summary>
        public void OnDisconnected(int sessionId)
        {
            lock (_gate)
            {
                if (!_sessions.TryGetValue(sessionId, out PlayerSession? session))
                {
                    return;
                }

                CancelPendingUploadsOf(sessionId);
                LeaveCurrentRoom(session, PlayerLeftReason.Disconnected);
                _voice.Leave(session);
                _sessions.Remove(sessionId);
                _logger.LogInformation("Session {SessionId} disconnected.", sessionId);
            }
        }

        /// <summary>A frame could not be decoded. Too many of them close the connection.</summary>
        public void OnInvalidPacket(int sessionId, string reason)
        {
            lock (_gate)
            {
                if (!_sessions.TryGetValue(sessionId, out PlayerSession? session))
                {
                    return;
                }

                session.InvalidPacketCount++;
                _logger.LogWarning("Session {SessionId}: invalid packet ({Reason}).", sessionId, reason);
                if (session.InvalidPacketCount >= MaxInvalidPacketsBeforeDisconnect)
                {
                    DisconnectFatal(session, ErrorCode.InvalidPacket, "Too many invalid packets.");
                }
            }
        }

        /// <summary>A decoded packet arrived.</summary>
        public void OnPacket(int sessionId, IXcPacket packet)
        {
            lock (_gate)
            {
                if (!_sessions.TryGetValue(sessionId, out PlayerSession? session))
                {
                    return;
                }

                session.LastActivityMs = _clock.NowMs;

                // VoiceAudio uses its own dedicated rate limiter (50 Hz nominal) so it never
                // starves or trips the lobby/gameplay rate limiter on shared connections.
                if (!(packet is VoiceAudioPacket) && !PassesRateLimit(session))
                {
                    return;
                }

                try
                {
                    Route(session, packet);
                }
                catch (Exception ex)
                {
                    // One bad packet must never take the server down (AGENTS.md rule 11).
                    _logger.LogError(ex, "Session {SessionId}: handler for {PacketId} failed.", sessionId, packet.Id);
                    SendError(session, ErrorCode.Unknown, "Internal server error.");
                }
            }
        }

        /// <summary>Periodic timeouts (handshake, heartbeat, loading, results, empty rooms).</summary>
        public void Tick()
        {
            lock (_gate)
            {
                long nowMs = _clock.NowMs;
                long handshakeTimeoutMs = (long)_options.HandshakeTimeoutSec * MillisecondsPerSecond;
                int effectiveHeartbeatSec = _options.GetEffectiveHeartbeatTimeoutSec();
                long heartbeatTimeoutMs = (long)effectiveHeartbeatSec * MillisecondsPerSecond;
                long voiceHeartbeatTimeoutMs = (long)Math.Max(effectiveHeartbeatSec, MinVoiceHeartbeatTimeoutSec) * MillisecondsPerSecond;

                foreach (PlayerSession session in _sessions.Values.ToList())
                {
                    if (!session.IsHandshakeDone)
                    {
                        if (nowMs - session.ConnectedAtMs >= handshakeTimeoutMs)
                        {
                            DisconnectFatal(session, ErrorCode.HandshakeRequired, "No Hello received in time.");
                        }
                    }
                    else
                    {
                        long limitMs = session.IsVoiceOnly ? voiceHeartbeatTimeoutMs : heartbeatTimeoutMs;
                        long idleMs = nowMs - session.LastActivityMs;
                        if (idleMs >= limitMs)
                        {
                            if (session.RoomCode != null && _rooms.Find(session.RoomCode)?.Round.IsLoading(session.SessionId) == true)
                            {
                                continue;
                            }

                            long idleSec = idleMs / MillisecondsPerSecond;
                            _logger.LogWarning(
                                "Session {SessionId} ({UserName}) timed out after {IdleSec}s without heartbeat -> removing from lobby",
                                session.SessionId, session.Info.Name, idleSec);
                            DisconnectFatal(session, ErrorCode.Timeout, $"Timed out after {idleSec}s without heartbeat.");
                        }
                    }
                }

                _rooms.Tick(nowMs);
                ExpireReconnectHosts(nowMs);
                foreach ((string hash, IReadOnlyCollection<int> waiting) in _maps.Expire(nowMs))
                {
                    _logger.LogInformation("Map share {Hash}: upload timed out.", hash);
                    NotifyMapShare(hash, waiting, available: false);
                }
            }
        }

        /// <summary>True if a PUT /maps/{hash}?token=… matches an active upload request (checked before reading the body).</summary>
        public bool IsValidSharedMapUpload(string hash, string token)
        {
            lock (_gate)
            {
                return _maps.IsUploadTokenValid(hash.ToUpperInvariant(), token, _clock.NowMs);
            }
        }

        /// <summary>PUT /maps/{hash}?token=…: stores a shared map. False if the token or size is not accepted.</summary>
        public bool AcceptSharedMap(string hash, string token, byte[] data)
        {
            lock (_gate)
            {
                hash = hash.ToUpperInvariant();
                IReadOnlyCollection<int>? waiting = _maps.Complete(hash, token, data, _clock.NowMs);
                if (waiting == null)
                {
                    return false;
                }

                _logger.LogInformation("Map share {Hash}: {Bytes} bytes uploaded, {Count} player(s) waiting.", hash, data.Length, waiting.Count);
                NotifyMapShare(hash, waiting, available: true);
                return true;
            }
        }

        /// <summary>GET /maps/{hash}: the shared archive, or null.</summary>
        public byte[]? GetSharedMap(string hash)
        {
            lock (_gate)
            {
                return _maps.Get(hash.ToUpperInvariant(), _clock.NowMs);
            }
        }

        /// <summary>Largest accepted shared archive (PUT body limit).</summary>
        public long MaxSharedMapBytes => _maps.MaxMapBytes;

        /// <summary>
        /// A player lacks the room's map and BeatSaver does not have it: ask a member who has it
        /// to upload it. Only the room's current selection can be requested.
        /// </summary>
        private ErrorCode? HandleMapShareRequest(PlayerSession session, Room room, string requestedHash)
        {
            string hash = requestedHash.ToUpperInvariant();
            if (!Sharing.MapShareStore.IsValidHash(hash) || room.Selection?.Level.CustomLevelHash?.ToUpperInvariant() != hash)
            {
                return ErrorCode.InvalidState;
            }

            if (_maps.Get(hash, _clock.NowMs) != null)
            {
                NotifyMapShare(hash, new[] { session.SessionId }, available: true);
                return null;
            }

            if (_maps.IsUploadPending(hash))
            {
                _maps.AddWaiting(hash, session.SessionId);
                return null;
            }

            RoomMember? holder = room.Members.FirstOrDefault(m => m.PlayerId != session.SessionId && m.MapAvailability == MapAvailability.Ready);
            if (holder == null)
            {
                NotifyMapShare(hash, new[] { session.SessionId }, available: false);
                return null;
            }

            string token = _maps.RequestUpload(hash, holder.PlayerId, session.SessionId, _clock.NowMs);
            _sink.Send(holder.PlayerId, new UploadMapSharePacket { Hash = hash, Token = token });
            _logger.LogInformation("Map share {Hash}: asked player {Holder} to upload for {Requester}.", hash, holder.PlayerId, session.SessionId);
            return null;
        }

        private void NotifyMapShare(string hash, IEnumerable<int> playerIds, bool available)
        {
            foreach (int id in playerIds)
            {
                _sink.Send(id, new MapShareStatusPacket { Hash = hash, Available = available });
            }
        }

        /// <summary>Creates a room for POST /rooms. Returns null if the server is full.</summary>
        public CreatedRoom? CreateRoom()
        {
            lock (_gate)
            {
                Room? room = _rooms.Create(_clock.NowMs);
                return room == null ? null : new CreatedRoom(room.Code, room.HostKey);
            }
        }

        /// <summary>Public room summary for GET /rooms/{code}, or null.</summary>
        public RoomSummary? GetRoomSummary(string code)
        {
            lock (_gate)
            {
                Room? room = _rooms.Find(code);
                if (room == null)
                {
                    return null;
                }

                return Summarize(room);
            }
        }

        /// <summary>Public rooms for GET /rooms (the browser): public custom rooms and Quick Play rooms with players.</summary>
        public List<RoomSummary> GetPublicRooms()
        {
            lock (_gate)
            {
                return _rooms.All
                    .Where(r => r.Settings.IsPublic && r.Members.Count > 0)
                    .OrderBy(r => r.Kind)
                    .ThenByDescending(r => r.Members.Count)
                    .Select(Summarize)
                    .ToList();
            }
        }

        /// <summary>POST /quickplay: code of an open Quick Play room for these difficulties (created if needed), or null if full.</summary>
        public string? FindQuickPlayRoom(DifficultyMask difficulties)
        {
            lock (_gate)
            {
                DifficultyMask mask = difficulties & DifficultyMask.All;
                return _rooms.FindOrCreateQuickPlay(mask == DifficultyMask.None ? DifficultyMask.All : mask, _clock.NowMs)?.Code;
            }
        }

        private static RoomSummary Summarize(Room room) => new RoomSummary(room.Code, room.Members.Count, room.Settings.MaxPlayers,
            room.Phase.ToString(), room.Selection?.SongName, room.DisplayName, room.Kind.ToString(), (int)room.Difficulties);

        /// <summary>Counters for GET /status.</summary>
        public (int Rooms, int Players) GetCounts()
        {
            lock (_gate)
            {
                return (_rooms.Count, _sessions.Values.Count(s => s.IsHandshakeDone));
            }
        }

        private void Route(PlayerSession session, IXcPacket packet)
        {
            if (!session.IsHandshakeDone)
            {
                if (packet is HelloPacket hello)
                {
                    HandleHello(session, hello);
                }
                else
                {
                    DisconnectFatal(session, ErrorCode.HandshakeRequired, "First packet must be Hello.");
                }

                return;
            }

            switch (packet)
            {
                case PingPacket ping:
                    _sink.Send(session.SessionId, new PongPacket { ClientTimeMs = ping.ClientTimeMs, ServerTimeMs = _clock.NowMs });
                    break;
                case JoinRoomPacket join:
                    HandleJoin(session, join);
                    break;
                case LeaveRoomPacket _:
                    LeaveCurrentRoom(session, PlayerLeftReason.Left);
                    break;
                case ClientModsPacket mods:
                    HandleClientMods(session, mods);
                    break;
                case SetAvatarLookPacket look:
                    session.AvatarLook = look.Look;
                    if (session.RoomCode != null)
                    {
                        _rooms.Find(session.RoomCode)?.Broadcast(
                            new PlayerAvatarLookPacket { PlayerId = session.SessionId, Look = look.Look }, exceptPlayerId: session.SessionId);
                    }

                    break;
                case JoinVoiceChannelPacket joinVoice:
                    ErrorCode? voiceErr = _voice.Join(session, joinVoice.ChannelKey, joinVoice.DisplayName, joinVoice.IsMuted);
                    if (voiceErr != null)
                    {
                        SendError(session, voiceErr.Value, "Cannot join voice channel.");
                    }

                    break;
                case LeaveVoiceChannelPacket _:
                    _voice.Leave(session);
                    break;
                case VoiceMuteStatePacket mute:
                    _voice.SetMute(session, mute.IsMuted);
                    break;
                case VoiceAudioPacket audio:
                    _voice.RelayAudio(session, audio, _clock.NowMs);
                    break;
                default:
                    RouteRoomPacket(session, packet);
                    break;
            }
        }

        private void RouteRoomPacket(PlayerSession session, IXcPacket packet)
        {
            Room? room = session.RoomCode == null ? null : _rooms.Find(session.RoomCode);
            if (room == null)
            {
                SendError(session, ErrorCode.NotInRoom, $"{packet.Id} requires a room.");
                return;
            }

            int id = session.SessionId;
            long nowMs = _clock.NowMs;
            ErrorCode? error = packet switch
            {
                SetPlayerStatePacket p => room.SetPlayerState(id, p.IsReady, p.MapAvailability),
                SelectLevelPacket p => room.SelectLevel(id, p.Selection, nowMs),
                RoomSettingsPacket p => room.UpdateSettings(id, p.Settings),
                RoomRulesPacket p => room.UpdateRules(id, p.ForbiddenModIds),
                SuggestPacket p => room.Suggest(id, p.Suggestion, nowMs),
                SetPlayerOptionsPacket p => room.SetPlayerOptions(id, p.Options),
                MapProgressPacket p => room.RelayMapProgress(id, p.Percent),
                RequestMapSharePacket p => HandleMapShareRequest(session, room, p.Hash),
                KickPlayerPacket p => HandleKick(room, id, p.PlayerId, nowMs),
                BanPlayerPacket p => HandleBan(room, id, p.PlayerId, nowMs),
                TransferHostPacket p => room.TransferHost(id, p.PlayerId),
                StartRequestPacket p => room.RequestStart(id, p.Force, nowMs),
                CancelStartPacket _ => room.CancelStart(id),
                StopRoundPacket _ => room.StopRound(id),
                LevelLoadedPacket p => room.Round.OnLevelLoaded(id, p.Success, nowMs),
                ScoreUpdatePacket p => room.Round.OnScore(id, p.Score),
                LevelFinishedPacket p => room.Round.OnLevelFinished(id, p.Result, nowMs),
                JoinRoundPacket _ => room.Round.OnJoinRound(id, nowMs),
                PoseUpdatePacket p => room.RelayPose(id, p.Pose),
                NoteEventsPacket p => room.Round.OnNoteEvents(id, p.Events),
                RerollCodePacket _ => id != room.HostPlayerId ? ErrorCode.NotHost : _rooms.Reroll(room) ? (ErrorCode?)null : ErrorCode.Unknown,
                _ => ErrorCode.InvalidPacket,
            };

            // Live scores are fire-and-forget: errors for late Sequenced packets
            // (e.g. one arriving just after the round ended) would only be noise.
            if (error == ErrorCode.ForbiddenMods && room.Find(id) is RoomMember violator)
            {
                SendError(session, ErrorCode.ForbiddenMods, "Disable these mods to get ready: " + string.Join(", ", room.ForbiddenModsOf(violator)));
            }
            else if (error != null && (packet is ScoreUpdatePacket || packet is PoseUpdatePacket))
            {
                _logger.LogDebug("Session {SessionId}: {PacketId} rejected ({Code}).", id, packet.Id, error);
            }
            else if (error != null)
            {
                SendError(session, error.Value, $"{packet.Id} rejected.");
            }
        }

        private void HandleHello(PlayerSession session, HelloPacket hello)
        {
            if (hello.ProtocolVersion != ProtocolInfo.ProtocolVersion)
            {
                DisconnectFatal(session, ErrorCode.IncompatibleProtocol,
                    $"Server speaks protocol {ProtocolInfo.ProtocolVersion}, client {hello.ProtocolVersion}. Please update XC.");
                return;
            }

            session.IsHandshakeDone = true;
            session.IsVoiceOnly = hello.Capabilities.Contains("XC.Voice", StringComparer.OrdinalIgnoreCase)
                && !hello.Capabilities.Contains("XC.Multiplayer", StringComparer.OrdinalIgnoreCase);
            session.Info.UserId = hello.UserId.Trim();
            ReplaceOlderSessionsOf(session);
            session.Info.Name = SanitizeName(hello.UserName);
            session.Info.Platform = hello.Platform;

            _sink.Send(session.SessionId, new WelcomePacket
            {
                PlayerId = session.SessionId,
                ServerVersion = ServerVersion,
                ServerTimeMs = _clock.NowMs,
            });
            _logger.LogInformation("Session {SessionId}: hello from {UserId} (mod {ModVersion}).",
                session.SessionId, ShortenUserId(session.Info.UserId), hello.ModVersion);
        }

        /// <summary>
        /// A user who connects again (crash, network change) replaces the old connection at
        /// once instead of waiting for its timeout (idea from BeatUpRcelyte). Host rights of
        /// the old connection are kept for <see cref="ReconnectHostGraceMs"/>: rejoining the same
        /// room makes the user host again.
        /// </summary>
        private void ReplaceOlderSessionsOf(PlayerSession session)
        {
            string userId = session.Info.UserId;
            if (!UserIds.IsUnique(userId))
            {
                // Nothing to tell this connection from another player's: never displace on a guess.
                return;
            }

            foreach (PlayerSession old in _sessions.Values.Where(s => s != session && s.IsHandshakeDone && s.IsVoiceOnly == session.IsVoiceOnly && s.Info.UserId == userId).ToList())
            {
                Room? room = old.RoomCode == null ? null : _rooms.Find(old.RoomCode);
                if (room != null && room.HostPlayerId == old.SessionId)
                {
                    _reconnectHosts[userId] = (room.Code, _clock.NowMs + ReconnectHostGraceMs);
                }

                _logger.LogInformation("Session {Old}: replaced by session {New} (same user).", old.SessionId, session.SessionId);
                DisconnectFatal(old, ErrorCode.Replaced, "You connected again from somewhere else.");
            }
        }

        private void ExpireReconnectHosts(long nowMs)
        {
            foreach (string userId in _reconnectHosts.Where(kv => kv.Value.UntilMs <= nowMs).Select(kv => kv.Key).ToList())
            {
                _reconnectHosts.Remove(userId);
            }
        }

        private void CancelPendingUploadsOf(int uploaderId)
        {
            foreach ((string hash, IReadOnlyCollection<int> waiting) in _maps.CancelUploadsByUploader(uploaderId))
            {
                _logger.LogInformation("Map share {Hash}: uploader {Uploader} left before completing upload.", hash, uploaderId);
                NotifyMapShare(hash, waiting, available: false);
            }
        }

        private void HandleClientMods(PlayerSession session, ClientModsPacket mods)
        {
            session.ModIds.Clear();
            session.ModIds.UnionWith(mods.ModIds.Select(id => id.Trim()).Where(id => id.Length > 0));
            if (session.RoomCode != null)
            {
                _rooms.Find(session.RoomCode)?.ReevaluateRules();
            }
        }

        private void HandleJoin(PlayerSession session, JoinRoomPacket join)
        {
            if (session.RoomCode != null)
            {
                SendError(session, ErrorCode.AlreadyInRoom, "Leave the current room first.");
                return;
            }

            Room? room = _rooms.Find(join.RoomCode);
            if (room == null)
            {
                SendError(session, ErrorCode.RoomNotFound, "Room not found.");
                return;
            }

            ErrorCode? error = room.Join(session, join.HostKey, _clock.NowMs);
            if (error != null)
            {
                string message = error == ErrorCode.Banned
                    ? "You are banned from this lobby."
                    : "Cannot join room.";
                SendError(session, error.Value, message);
                return;
            }

            if (_reconnectHosts.TryGetValue(session.Info.UserId, out (string RoomCode, long UntilMs) reclaim))
            {
                _reconnectHosts.Remove(session.Info.UserId);
                if (string.Equals(reclaim.RoomCode, room.Code, StringComparison.Ordinal) && _clock.NowMs <= reclaim.UntilMs)
                {
                    room.ReclaimHost(session.SessionId);
                }
            }
        }

        private void LeaveCurrentRoom(PlayerSession session, PlayerLeftReason reason)
        {
            if (session.RoomCode == null)
            {
                return;
            }

            CancelPendingUploadsOf(session.SessionId);
            _rooms.Find(session.RoomCode)?.Remove(session.SessionId, reason, _clock.NowMs);
            session.RoomCode = null;
        }

        private bool PassesRateLimit(PlayerSession session)
        {
            long nowMs = _clock.NowMs;
            if (session.RateLimiter.TryTake(nowMs))
            {
                return true;
            }

            if (session.LastRateLimitNoticeMs == null || nowMs - session.LastRateLimitNoticeMs.Value >= RateLimitNoticeIntervalMs)
            {
                session.LastRateLimitNoticeMs = nowMs;
                _logger.LogWarning("Session {SessionId}: rate limit exceeded, dropping packets.", session.SessionId);
                SendError(session, ErrorCode.RateLimited, "Too many packets.");
            }

            return false;
        }

        private void SendError(PlayerSession session, ErrorCode code, string message)
        {
            _sink.Send(session.SessionId, new ErrorPacket { Code = code, Message = message });
        }

        private ErrorCode? HandleKick(Room room, int hostId, int targetId, long nowMs)
        {
            ErrorCode? error = room.Kick(hostId, targetId, nowMs);
            if (error == null)
            {
                CancelPendingUploadsOf(targetId);
            }

            return error;
        }

        private ErrorCode? HandleBan(Room room, int hostId, int targetId, long nowMs)
        {
            ErrorCode? error = room.Ban(hostId, targetId, nowMs);
            if (error == null)
            {
                CancelPendingUploadsOf(targetId);
            }

            return error;
        }

        private void DisconnectFatal(PlayerSession session, ErrorCode code, string message)
        {
            _logger.LogWarning("Session {SessionId}: disconnecting ({Code}: {Message}).", session.SessionId, code, message);
            CancelPendingUploadsOf(session.SessionId);
            LeaveCurrentRoom(session, PlayerLeftReason.Disconnected);
            _voice.Leave(session);
            _sessions.Remove(session.SessionId);
            _sink.Disconnect(session.SessionId, new ErrorPacket { Code = code, Message = message, IsFatal = true });
        }

        private static string SanitizeName(string name)
        {
            // Strip control characters so names cannot break UI layouts or logs.
            string cleaned = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
            return cleaned.Length == 0 ? DefaultPlayerName : cleaned;
        }

        private static string ShortenUserId(string userId) =>
            userId.Length <= 4 ? userId : userId.Substring(0, 4) + "…";
    }
}
