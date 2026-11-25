#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using XC.Protocol.Models;
using XC.Server.Configuration;

namespace XC.Server.Rooms
{
    /// <summary>
    /// Runs a Quick Play room without a host: when enough players are ready and somebody
    /// suggested a level, it picks the most suggested level (see <see cref="Vote"/>) and starts the room's
    /// <see cref="StartSequence"/> with the ready players.
    /// </summary>
    /// <remarks>
    /// Trigger: everybody ready, or at least half of the players ready for
    /// <see cref="XcServerOptions.QuickPlayPartialReadyWaitSec"/>. Others can still join the
    /// round later (#6).
    /// </remarks>
    internal sealed class QuickPlayCoordinator
    {
        private const int MillisecondsPerSecond = 1000;

        /// <summary>
        /// The level most players suggested (same level and difficulty); ties go to the
        /// suggestion made first (vote rule from BeatUpRcelyte).
        /// </summary>
        public static LevelSelection Vote(IReadOnlyCollection<RoomMember> suggesters) => suggesters
            .GroupBy(m => (m.Suggestion.Level!.Level.LevelId, m.Suggestion.Level.Level.Characteristic, m.Suggestion.Level.Level.Difficulty))
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Min(m => m.SuggestedAtMs))
            .First()
            .OrderBy(m => m.SuggestedAtMs)
            .First().Suggestion.Level!;

        private readonly Room _room;
        private readonly XcServerOptions _options;
        private long? _partialReadySinceMs;

        public QuickPlayCoordinator(Room room, XcServerOptions options)
        {
            _room = room;
            _options = options;
        }

        /// <summary>Called by the room every server tick and on joins/leaves.</summary>
        public void Tick(long nowMs)
        {
            if (_room.Phase != RoomPhase.Lobby || _room.Start.IsActive)
            {
                _partialReadySinceMs = null;
                return;
            }

            List<RoomMember> ready = _room.Members.Where(m => m.IsReady && !_room.ViolatesRules(m)).ToList();
            int total = _room.Members.Count;
            bool everybodyReady = total > 0 && ready.Count == total;
            bool halfReady = ready.Count > 0 && ready.Count * 2 >= total;
            _partialReadySinceMs = halfReady ? _partialReadySinceMs ?? nowMs : (long?)null;
            bool waitedLongEnough = _partialReadySinceMs != null
                && nowMs - _partialReadySinceMs.Value >= (long)_options.QuickPlayPartialReadyWaitSec * MillisecondsPerSecond;

            List<RoomMember> suggesters = _room.Members.Where(m => m.Suggestion.Level != null).ToList();
            if ((!everybodyReady && !waitedLongEnough) || suggesters.Count == 0)
            {
                return;
            }

            LevelSelection level = Vote(suggesters);

            // Quick Play plays without modifiers, like the vanilla Quick Play.
            _room.ApplySelection(new LevelSelection
            {
                Level = level.Level,
                SongName = level.SongName,
                SongAuthor = level.SongAuthor,
                Mapper = level.Mapper,
            }, resetReady: false);
            _partialReadySinceMs = null;
            _room.Start.Begin(ready.Select(m => m.PlayerId), nowMs);
        }
    }
}
