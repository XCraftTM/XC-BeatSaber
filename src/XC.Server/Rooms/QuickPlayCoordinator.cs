#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using XC.Protocol.Models;
using XC.Server.Configuration;

namespace XC.Server.Rooms
{
    /// <summary>
    /// Runs a Quick Play room without a host: when enough players are ready, it picks the most
    /// suggested level (see <see cref="Vote"/>), or a song of the server's pool if nobody suggested
    /// one (<see cref="FromPool"/>), and starts the room's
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
        private readonly Random _random;
        private long? _partialReadySinceMs;

        public QuickPlayCoordinator(Room room, XcServerOptions options, Random? random = null)
        {
            _room = room;
            _options = options;
            _random = random ?? new Random();
        }

        /// <summary>
        /// A random pool song with a difficulty the room allows (random among those), or null.
        /// </summary>
        public static LevelSelection? FromPool(IReadOnlyList<PoolSong> pool, DifficultyMask allowed, Random random)
        {
            var candidates = pool
                .Where(s => !string.IsNullOrWhiteSpace(s.LevelId))
                .Select(s => (Song: s, Difficulties: s.Difficulties.Distinct().Where(d => allowed.Contains(d)).ToList()))
                .Where(c => c.Difficulties.Count > 0)
                .ToList();
            if (candidates.Count == 0)
            {
                return null;
            }

            var (song, difficulties) = candidates[random.Next(candidates.Count)];
            return new LevelSelection
            {
                Level = new LevelRef { LevelId = song.LevelId, Characteristic = "Standard", Difficulty = difficulties[random.Next(difficulties.Count)] },
                SongName = song.SongName,
                SongAuthor = song.SongAuthor,
                Mapper = song.Mapper,
            };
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

            if (!everybodyReady && !waitedLongEnough)
            {
                return;
            }

            // Nobody suggested a song: the server's pool (if configured).
            List<RoomMember> suggesters = _room.Members.Where(m => m.Suggestion.Level != null).ToList();
            LevelSelection? level = suggesters.Count > 0 ? Vote(suggesters) : FromPool(_options.SongPool, _room.Difficulties, _random);
            if (level == null)
            {
                return;
            }

            // Quick Play plays without modifiers, like the vanilla Quick Play.
            _room.ApplySelection(new LevelSelection
            {
                Level = level.Level,
                SongName = level.SongName,
                SongAuthor = level.SongAuthor,
                Mapper = level.Mapper,
                RequiredCapabilities = new List<string>(level.RequiredCapabilities),
            }, resetReady: false);
            _partialReadySinceMs = null;
            _room.Start.Begin(ready.Select(m => m.PlayerId), nowMs);
        }
    }
}
