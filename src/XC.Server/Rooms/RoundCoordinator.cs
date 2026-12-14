#nullable enable
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Server.Configuration;

namespace XC.Server.Rooms
{
    /// <summary>
    /// State machine of one round: Lobby → Loading → Playing → (results) → Lobby.
    /// </summary>
    /// <remarks>
    /// Core idea (PLAN.md 0): every client plays a normal solo level; the server
    /// only decides who plays, when the song starts and when the round is over.
    /// Not thread-safe; called under the hub lock like <see cref="Room"/>.
    /// </remarks>
    internal sealed class RoundCoordinator
    {
        private const int MillisecondsPerSecond = 1000;
        private const int MillisecondsPerMinute = 60 * MillisecondsPerSecond;

        private readonly Room _room;
        private readonly XcServerOptions _options;
        private readonly ILogger _logger;

        private readonly List<int> _participants = new List<int>();
        private readonly HashSet<int> _loaded = new HashSet<int>();
        private readonly Dictionary<int, PlayerResult> _results = new Dictionary<int, PlayerResult>();
        private readonly Dictionary<int, string> _participantNames = new Dictionary<int, string>();
        // Departed results fill spare slots only. Never count them against the live roster.
        private readonly List<PlayerResult> _departed = new List<PlayerResult>();
        private readonly Dictionary<int, long> _lateJoinersLoading = new Dictionary<int, long>();
        private LevelSelection? _selection;

        private long _loadDeadlineServerMs;
        private long? _resultsDeadlineServerMs;

        public RoundCoordinator(Room room, XcServerOptions options, ILogger logger)
        {
            _room = room;
            _options = options;
            _logger = logger;
        }

        /// <summary>Current phase of the room.</summary>
        public RoomPhase Phase { get; private set; } = RoomPhase.Lobby;

        /// <summary>Song start of the running round, 0 if none.</summary>
        public long StartTimeServerMs { get; private set; }

        /// <summary>Player ids taking part in the current round.</summary>
        public IReadOnlyList<int> Participants => _participants;

        // Unity may block the client heartbeat while loading. Tick still enforces the load deadline.
        public bool IsLoading(int id) => _lateJoinersLoading.ContainsKey(id)
            || (Phase == RoomPhase.Loading && _participants.Contains(id) && !_loaded.Contains(id));

        /// <summary>Begins loading. Caller has checked host rights and readiness.</summary>
        public void Start(LevelSelection selection, List<int> participantIds, long nowMs)
        {
            ResetRoundData();
            _selection = selection;
            _participants.AddRange(participantIds);
            foreach (int id in participantIds)
            {
                _participantNames[id] = _room.Find(id)?.Session.Info.Name ?? string.Empty;
            }

            Phase = RoomPhase.Loading;
            _loadDeadlineServerMs = nowMs + (long)_options.LoadTimeoutSec * MillisecondsPerSecond;

            var packet = new LoadLevelPacket
            {
                Selection = selection,
                LoadDeadlineServerMs = _loadDeadlineServerMs,
                AllowScoreSubmission = _room.Settings.AllowScoreSubmission,
            };
            packet.ParticipantIds.AddRange(_participants);
            _room.Broadcast(packet);
            _logger.LogInformation("Room {Code}: loading round with {Count} participant(s).", _room.Code, _participants.Count);
        }

        /// <summary>
        /// A room member joins the running round mid-song (#6). They load the level and
        /// start at the current song position once they report LevelLoaded.
        /// </summary>
        public ErrorCode? OnJoinRound(int playerId, long nowMs)
        {
            // A participant who quit the level (e.g. to switch difficulty) may come back.
            bool quitBefore = _results.TryGetValue(playerId, out PlayerResult? earlier) && earlier.EndReason == LevelEndReason.Quit;
            if (Phase != RoomPhase.Playing || _selection == null || (IsActiveParticipant(playerId) && !quitBefore))
            {
                return ErrorCode.InvalidState;
            }

            RoomMember? member = _room.Find(playerId);
            if (member == null || _lateJoinersLoading.ContainsKey(playerId))
            {
                return ErrorCode.InvalidState;
            }

            if (_room.ViolatesRules(member))
            {
                return ErrorCode.ForbiddenMods;
            }

            if (member.MapAvailability != MapAvailability.Ready && member.MapAvailability != MapAvailability.Unknown)
            {
                return ErrorCode.MapNotReady;
            }

            long deadlineMs = nowMs + (long)_options.LoadTimeoutSec * MillisecondsPerSecond;
            _lateJoinersLoading[playerId] = deadlineMs;

            var load = new LoadLevelPacket
            {
                Selection = _selection,
                LoadDeadlineServerMs = deadlineMs,
                AllowScoreSubmission = false,   // joining mid-song is like practice (E4)
            };
            load.ParticipantIds.AddRange(_participants.Where(IsPlayingParticipant));
            load.ParticipantIds.Add(playerId);
            _room.SendTo(playerId, load);
            _logger.LogInformation("Room {Code}: player {PlayerId} joins the running round.", _room.Code, playerId);
            return null;
        }

        /// <summary>
        /// A participant's note events (live replay): relayed to everybody else in the room,
        /// spectators included. Ignored outside a running round or from non-participants.
        /// </summary>
        public ErrorCode? OnNoteEvents(int playerId, IReadOnlyList<NoteEvent> events)
        {
            if (Phase != RoomPhase.Playing || !IsPlayingParticipant(playerId))
            {
                return null;   // late batches right after the round are harmless
            }

            var relay = new PlayerNoteEventsPacket { PlayerId = playerId };
            relay.Events.AddRange(events);
            _room.Broadcast(relay, exceptPlayerId: playerId);
            return null;
        }

        /// <summary>A participant reports the load result.</summary>
        public ErrorCode? OnLevelLoaded(int playerId, bool success, long nowMs)
        {
            if (Phase == RoomPhase.Playing && _lateJoinersLoading.Remove(playerId, out long deadline))
            {
                return OnLateJoinerLoaded(playerId, success && nowMs < deadline);
            }

            if (Phase != RoomPhase.Loading || !IsActiveParticipant(playerId))
            {
                return ErrorCode.InvalidState;
            }

            if (nowMs >= _loadDeadlineServerMs)
            {
                CheckLoadingComplete(nowMs, deadlinePassed: true);
                return null;
            }

            if (success)
            {
                _loaded.Add(playerId);
            }
            else
            {
                _logger.LogWarning("Room {Code}: player {PlayerId} failed to load the level.", _room.Code, playerId);
                DropParticipant(playerId);
            }

            CheckLoadingComplete(nowMs, deadlinePassed: false);
            return null;
        }

        /// <summary>Relays a live score to everybody else in the room.</summary>
        public ErrorCode? OnScore(int playerId, ScoreSnapshot score)
        {
            if (Phase != RoomPhase.Playing || !IsPlayingParticipant(playerId))
            {
                return ErrorCode.InvalidState;
            }

            if (!score.IsValid())
            {
                return ErrorCode.InvalidPacket;
            }

            _room.Broadcast(new PlayerScorePacket { PlayerId = playerId, Score = score }, exceptPlayerId: playerId);
            return null;
        }

        /// <summary>Stores a participant's final result; ends the round when everybody is done (#2).</summary>
        public ErrorCode? OnLevelFinished(int playerId, PlayerResult result, long nowMs)
        {
            if (Phase != RoomPhase.Playing || !IsPlayingParticipant(playerId) || _results.ContainsKey(playerId))
            {
                return ErrorCode.InvalidState;
            }

            if (!result.IsValid() || result.EndReason == LevelEndReason.DidNotFinish)
            {
                return ErrorCode.InvalidPacket;
            }

            // Identity always comes from the server, never from the packet.
            result.PlayerId = playerId;
            result.PlayerName = _participantNames[playerId];
            _results[playerId] = result;

            // Only a cleared finish starts the short tail timer for other players; an early
            // fail or quit mid-song must never abort everybody else's run.
            if (result.EndReason == LevelEndReason.Cleared && _resultsDeadlineServerMs == null)
            {
                _resultsDeadlineServerMs = nowMs + (long)_room.Settings.ResultsTimeoutSec * MillisecondsPerSecond;
            }

            if (AllActiveParticipantsFinished())
            {
                Finish("all participants finished");
            }
            else
            {
                PublishRoster();
            }

            return null;
        }

        /// <summary>Host aborts a loading or running round for everyone and returns the room to the lobby.</summary>
        public void AbortByHost()
        {
            if (Phase == RoomPhase.Lobby)
            {
                return;
            }

            if (Phase == RoomPhase.Loading)
            {
                _logger.LogInformation("Room {Code}: round aborted by host while loading.", _room.Code);
                _room.Broadcast(new ResultsPacket());
                ReturnToLobby();
                return;
            }

            Finish("aborted by host");
        }

        /// <summary>A player left the room or disconnected.</summary>
        public void OnPlayerRemoved(int playerId, long nowMs)
        {
            if (Phase == RoomPhase.Lobby)
            {
                return;
            }

            bool pending = _lateJoinersLoading.Remove(playerId);
            if (!pending && !_participants.Contains(playerId))
            {
                return;
            }

            if (Phase == RoomPhase.Loading)
            {
                DropParticipant(playerId);
                CheckLoadingComplete(nowMs, deadlinePassed: false);
                return;
            }

            if (_participants.Contains(playerId))
            {
                _departed.Add(_results.Remove(playerId, out PlayerResult? result) ? result : new PlayerResult
                {
                    PlayerId = playerId,
                    PlayerName = _participantNames[playerId],
                    EndReason = LevelEndReason.DidNotFinish,
                });
                if (_departed.Count > ProtocolInfo.MaxPlayersPerRoom)
                {
                    _departed.RemoveAt(0);
                }

                DropParticipant(playerId);
            }

            if (AllActiveParticipantsFinished())
            {
                Finish("remaining participants finished");
            }
        }

        /// <summary>Checks load, results and safety timeouts.</summary>
        public void Tick(long nowMs)
        {
            if (Phase == RoomPhase.Loading && nowMs >= _loadDeadlineServerMs)
            {
                CheckLoadingComplete(nowMs, deadlinePassed: true);
            }
            else if (Phase == RoomPhase.Playing)
            {
                ExpireLateJoiners(nowMs);
                if (Phase != RoomPhase.Playing)
                {
                    return;
                }

                if (_resultsDeadlineServerMs != null && nowMs >= _resultsDeadlineServerMs)
                {
                    Finish("results timeout");
                }
                else if (nowMs >= StartTimeServerMs + (long)_options.MaxRoundDurationMin * MillisecondsPerMinute)
                {
                    Finish("maximum round duration");
                }
            }
        }

        private void ExpireLateJoiners(long nowMs)
        {
            List<int> expired = _lateJoinersLoading.Where(kv => nowMs >= kv.Value).Select(kv => kv.Key).ToList();
            if (expired.Count == 0)
            {
                return;
            }

            foreach (int lateId in expired)
            {
                _lateJoinersLoading.Remove(lateId);
                _logger.LogWarning("Room {Code}: late joiner {PlayerId} did not load in time.", _room.Code, lateId);
                RejectLoad(lateId);
            }

            if (AllActiveParticipantsFinished())
            {
                Finish("remaining participants finished");
            }
        }

        private void CheckLoadingComplete(long nowMs, bool deadlinePassed)
        {
            if (deadlinePassed)
            {
                foreach (int lateId in _participants.Where(id => !_loaded.Contains(id)).ToList())
                {
                    _logger.LogWarning("Room {Code}: player {PlayerId} did not load in time.", _room.Code, lateId);
                    if (_loaded.Count > 0) RejectLoad(lateId);
                    DropParticipant(lateId);
                }
            }

            if (_participants.Count == 0)
            {
                Cancel();
            }
            else if (_participants.All(_loaded.Contains))
            {
                BeginPlaying(nowMs);
            }
        }

        private ErrorCode? OnLateJoinerLoaded(int playerId, bool success)
        {
            RoomMember? member = _room.Find(playerId);
            if (!success || member == null || _room.ViolatesRules(member))
            {
                RejectLoad(playerId);
                if (AllActiveParticipantsFinished())
                {
                    Finish("remaining participants finished");
                }

                return null;
            }

            if (!_participants.Contains(playerId))
            {
                _participants.Add(playerId);
            }
            _participantNames[playerId] = member.Session.Info.Name;
            _results.Remove(playerId);
            _departed.RemoveAll(result => result.PlayerId == playerId);

            // Same start time for everybody: the joiner skips ahead, the others just
            // learn the new participant list (for scoreboards and results).
            PublishRoster();
            return null;
        }

        private void RejectLoad(int playerId) => _room.SendTo(playerId, new ErrorPacket
        {
            Code = ErrorCode.RoundCancelled,
            Message = "Could not join this round. Return to the lobby and try again.",
        });

        /// <summary>Send the current roster to a new spectator without restarting anyone.</summary>
        public void SendRosterTo(int id)
        {
            if (Phase == RoomPhase.Playing)
            {
                _room.SendTo(id, CurrentRoster());
            }
        }

        private LevelStartPacket CurrentRoster()
        {
            var start = new LevelStartPacket { StartTimeServerMs = StartTimeServerMs };
            start.ParticipantIds.AddRange(_participants.Where(IsPlayingParticipant));
            return start;
        }

        private void PublishRoster()
        {
            var packet = CurrentRoster();
            foreach (var member in _room.Members)
            {
                // Older clients interpret every LevelStart as permission to release their gate.
                if (!_lateJoinersLoading.ContainsKey(member.PlayerId))
                {
                    _room.SendTo(member.PlayerId, packet);
                }
            }
        }

        private void BeginPlaying(long nowMs)
        {
            Phase = RoomPhase.Playing;
            StartTimeServerMs = nowMs + _options.StartLeadMs;

            var packet = new LevelStartPacket { StartTimeServerMs = StartTimeServerMs };
            packet.ParticipantIds.AddRange(_participants);
            _room.Broadcast(packet);
            _logger.LogInformation("Room {Code}: round starts at {StartTime} ({Count} player(s)).", _room.Code, StartTimeServerMs, _participants.Count);
        }

        private void Cancel()
        {
            _logger.LogWarning("Room {Code}: round cancelled, nobody loaded the level.", _room.Code);
            _room.Broadcast(new ErrorPacket { Code = ErrorCode.RoundCancelled, Message = "Nobody could load the level." });

            // An empty Results packet tells clients the room is back in the lobby.
            _room.Broadcast(new ResultsPacket());
            ReturnToLobby();
        }

        private void Finish(string reason)
        {
            var packet = new ResultsPacket();
            packet.Results.AddRange(BuildResults());
            _room.Broadcast(packet);
            _logger.LogInformation("Room {Code}: round finished ({Reason}).", _room.Code, reason);
            ReturnToLobby();
        }

        private IEnumerable<PlayerResult> BuildResults()
        {
            // The wire format has ten slots. Current members take priority over history.
            var history = _departed.TakeLast(ProtocolInfo.MaxPlayersPerRoom - _participants.Count);
            var finished = _results.Values.Concat(history.Where(r => r.EndReason != LevelEndReason.DidNotFinish));
            IEnumerable<PlayerResult> notFinished = _participants
                .Where(id => !_results.ContainsKey(id))
                .Select(id => new PlayerResult
                {
                    PlayerId = id,
                    PlayerName = _participantNames[id],
                    EndReason = LevelEndReason.DidNotFinish,
                });

            // Cleared before failed/quit, then by score: a failed run should not
            // win just because NoFail was off for others.
            return finished
                .OrderBy(r => r.EndReason == LevelEndReason.Cleared ? 0 : 1)
                .ThenByDescending(r => r.Score)
                .Concat(notFinished).Concat(history.Where(r => r.EndReason == LevelEndReason.DidNotFinish));
        }

        private void ReturnToLobby()
        {
            Phase = RoomPhase.Lobby;
            StartTimeServerMs = 0;
            ResetRoundData();
            if (_room.Kind == RoomKind.QuickPlay)
            {
                _room.ClearSelection();
                _room.ResetReadyStates();
            }

            _room.ClearSuggestions();
            _room.AdvancePicker();
        }

        private void ResetRoundData()
        {
            _participants.Clear();
            _loaded.Clear();
            _results.Clear();
            _participantNames.Clear();
            _departed.Clear();
            _lateJoinersLoading.Clear();
            _selection = null;
            _resultsDeadlineServerMs = null;
        }

        private void DropParticipant(int playerId)
        {
            _participants.Remove(playerId);
            _loaded.Remove(playerId);
            _participantNames.Remove(playerId);
        }

        private bool IsActiveParticipant(int playerId) =>
            _participants.Contains(playerId);

        private bool IsPlayingParticipant(int playerId) =>
            IsActiveParticipant(playerId) && !_results.ContainsKey(playerId);

        private bool AllActiveParticipantsFinished() =>
            _lateJoinersLoading.Count == 0 && _participants.All(_results.ContainsKey);
    }
}
