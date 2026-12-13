#nullable enable
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using XC.Protocol.Models;
using XC.Protocol.Packets.Lobby;
using XC.Server.Configuration;

namespace XC.Server.Rooms
{
    /// <summary>
    /// The way from "Start" to loading the level, for custom rooms and Quick Play:
    /// wait until every candidate has the map (download, at most
    /// <see cref="XcServerOptions.MapWaitSec"/>), then a short lobby countdown
    /// (room setting <see cref="RoomSettings.CountdownSec"/>, default <see cref="XcServerOptions.StartCountdownSec"/>),
    /// then start with everybody who has it.
    /// </summary>
    /// <remarks>
    /// During the countdown players can neither unready nor leave in the UI (client side);
    /// the server refuses "unready" then. Stage changes are announced with
    /// <see cref="RoomCountdownPacket"/>. With both durations 0 the round starts at once.
    /// </remarks>
    internal sealed class StartSequence
    {
        private const int MillisecondsPerSecond = 1000;

        private readonly Room _room;
        private readonly XcServerOptions _options;
        private readonly ILogger _logger;
        private readonly List<int> _candidates = new List<int>();

        public StartSequence(Room room, XcServerOptions options, ILogger logger)
        {
            _room = room;
            _options = options;
            _logger = logger;
        }

        /// <summary>Current stage.</summary>
        public StartStage Stage { get; private set; }

        /// <summary>Server time the current stage ends, 0 if none.</summary>
        public long EndServerMs { get; private set; }

        /// <summary>True while a start is pending.</summary>
        public bool IsActive => Stage != StartStage.None;

        /// <summary>Starts waiting for the candidates' maps.</summary>
        public void Begin(IEnumerable<int> candidateIds, long nowMs)
        {
            _candidates.Clear();
            _candidates.AddRange(candidateIds);
            if (AllMapsSettled() || _options.MapWaitSec <= 0)
            {
                if (!Participants().Any())
                {
                    Cancel("nobody has the level");
                    return;
                }

                SetStage(StartStage.Countdown, nowMs + (long)_room.Settings.CountdownSec * MillisecondsPerSecond);
                Tick(nowMs);
                return;
            }

            SetStage(StartStage.WaitingForMaps, nowMs + (long)_options.MapWaitSec * MillisecondsPerSecond);
            Tick(nowMs);
        }

        /// <summary>Drops a candidate (left, or unready in Quick Play while waiting).</summary>
        public void RemoveCandidate(int playerId) => _candidates.Remove(playerId);

        /// <summary>Stops a pending start.</summary>
        public void Cancel(string reason)
        {
            if (IsActive)
            {
                _logger.LogInformation("Room {Code}: start cancelled ({Reason}).", _room.Code, reason);
                _candidates.Clear();
                SetStage(StartStage.None, 0);
                if (_room.Kind == RoomKind.QuickPlay)
                {
                    _room.ResetReadyStates();
                }
            }
        }

        /// <summary>Advances the stages; called by the room every server tick.</summary>
        public void Tick(long nowMs)
        {
            _candidates.RemoveAll(id => _room.Find(id) == null);
            if (IsActive && _candidates.Count == 0)
            {
                Cancel("no players left");
            }

            if (Stage == StartStage.WaitingForMaps && (AllMapsSettled() || nowMs >= EndServerMs))
            {
                if (!Participants().Any())
                {
                    Cancel("nobody has the level");
                    return;
                }

                long countdownMs = (long)_room.Settings.CountdownSec * MillisecondsPerSecond;
                long remainingMs = System.Math.Max(0L, EndServerMs - nowMs);
                // Drop to the 5 s countdown when everyone finishes early; if already under 5 s
                // remaining on the map-wait timer, keep the shorter remaining time unchanged.
                long targetEndMs = nowMs + System.Math.Min(remainingMs, countdownMs);
                SetStage(StartStage.Countdown, targetEndMs);
            }

            if (Stage == StartStage.Countdown && !Participants().Any())
            {
                Cancel("nobody has the level");
                return;
            }

            if (Stage == StartStage.Countdown && nowMs >= EndServerMs)
            {
                List<int> participants = Participants().ToList();
                _candidates.Clear();
                SetStage(StartStage.None, 0);
                _room.StartRound(participants, nowMs);
            }
        }

        private bool AllMapsSettled() => _candidates.Select(_room.Find).All(m =>
            m != null && (m.MapAvailability == MapAvailability.Ready
                || m.MapAvailability == MapAvailability.Unavailable
                || m.MapAvailability == MapAvailability.MissingMods));

        private IEnumerable<int> Participants() => _candidates.Select(_room.Find)
            .Where(m => m != null && m.MapAvailability == MapAvailability.Ready && !_room.ViolatesRules(m))
            .Select(m => m!.PlayerId);

        private void SetStage(StartStage stage, long endServerMs)
        {
            if (stage == Stage && endServerMs == EndServerMs)
            {
                return;
            }

            Stage = stage;
            EndServerMs = endServerMs;
            _room.Broadcast(new RoomCountdownPacket { Stage = stage, EndServerMs = endServerMs });
            if (stage != StartStage.None)
            {
                _logger.LogInformation("Room {Code}: start stage {Stage} ({Count} candidate(s)).", _room.Code, stage, _candidates.Count);
            }
        }
    }
}
