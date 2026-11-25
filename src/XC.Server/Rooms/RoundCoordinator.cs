#nullable enable
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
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
        private readonly HashSet<int> _departed = new HashSet<int>();
        private readonly HashSet<int> _lateJoinersLoading = new HashSet<int>();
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
            _loadDeadlineServerMs = nowMs + _options.LoadTimeoutSec * MillisecondsPerSecond;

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
        public ErrorCode? OnJoinRound(int playerId)
        {
            // A participant who quit the level (e.g. to switch difficulty) may come back.
            bool quitBefore = _results.TryGetValue(playerId, out PlayerResult? earlier) && earlier.EndReason == LevelEndReason.Quit;
            if (Phase != RoomPhase.Playing || _selection == null || (IsActiveParticipant(playerId) && !quitBefore))
            {
                return ErrorCode.InvalidState;
            }

            _departed.Remove(playerId);
            _results.Remove(playerId);
            if (!_participants.Contains(playerId))
            {
                _participants.Add(playerId);
            }

            _participantNames[playerId] = _room.Find(playerId)?.Session.Info.Name ?? string.Empty;
            _lateJoinersLoading.Add(playerId);

            var load = new LoadLevelPacket
            {
                Selection = _selection,
                LoadDeadlineServerMs = 0,
                AllowScoreSubmission = false,   // joining mid-song is like practice (E4)
            };
            load.ParticipantIds.AddRange(_participants);
            _room.SendTo(playerId, load);
            _logger.LogInformation("Room {Code}: player {PlayerId} joins the running round.", _room.Code, playerId);
            return null;
        }

        /// <summary>
        /// A participant's note events (live replay): relayed to everybody else in the room,
        /// spectators included. Ignored outside a running round or from non-participants.
        /// </summary>
        public ErrorCode? OnNoteEvents(int playerId, System.Collections.Generic.IReadOnlyList<NoteEvent> events)
        {
            if (Phase != RoomPhase.Playing || !IsActiveParticipant(playerId))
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
            if (Phase == RoomPhase.Playing && _lateJoinersLoading.Remove(playerId))
            {
                return OnLateJoinerLoaded(playerId, success);
            }

            if (Phase != RoomPhase.Loading || !IsActiveParticipant(playerId))
            {
                return ErrorCode.InvalidState;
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
            if (Phase != RoomPhase.Playing || !IsActiveParticipant(playerId))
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
            if (Phase != RoomPhase.Playing || !IsActiveParticipant(playerId) || _results.ContainsKey(playerId))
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

            if (_resultsDeadlineServerMs == null)
            {
                _resultsDeadlineServerMs = nowMs + _room.Settings.ResultsTimeoutSec * MillisecondsPerSecond;
            }

            if (AllActiveParticipantsFinished())
            {
                Finish("all participants finished");
            }

            return null;
        }

        /// <summary>A player left the room or disconnected.</summary>
        public void OnPlayerRemoved(int playerId, long nowMs)
        {
            if (Phase == RoomPhase.Lobby || !_participants.Contains(playerId))
            {
                return;
            }

            if (Phase == RoomPhase.Loading)
            {
                DropParticipant(playerId);
                CheckLoadingComplete(nowMs, deadlinePassed: false);
                return;
            }

            // While playing, the player stays in the results as "did not finish".
            _departed.Add(playerId);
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

        private void CheckLoadingComplete(long nowMs, bool deadlinePassed)
        {
            if (deadlinePassed)
            {
                foreach (int lateId in _participants.Where(id => !_loaded.Contains(id)).ToList())
                {
                    _logger.LogWarning("Room {Code}: player {PlayerId} did not load in time.", _room.Code, lateId);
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
            if (!success)
            {
                DropParticipant(playerId);
                return null;
            }

            // Same start time for everybody: the joiner skips ahead, the others just
            // learn the new participant list (for scoreboards and results).
            var start = new LevelStartPacket { StartTimeServerMs = StartTimeServerMs };
            start.ParticipantIds.AddRange(_participants);
            _room.Broadcast(start);
            return null;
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
            IEnumerable<PlayerResult> finished = _results.Values;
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
                .Concat(notFinished);
        }

        private void ReturnToLobby()
        {
            Phase = RoomPhase.Lobby;
            StartTimeServerMs = 0;
            ResetRoundData();
            _room.ResetReadyStates();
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
            _participants.Contains(playerId) && !_departed.Contains(playerId);

        private bool AllActiveParticipantsFinished() =>
            _participants.Where(id => !_departed.Contains(id)).All(_results.ContainsKey);
    }
}
