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
    /// suggested a level, it picks one of the suggestions at random and starts the room's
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

        private readonly Room _room;
        private readonly XcServerOptions _options;
        private readonly Random _random = new Random();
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

            List<Suggestion> candidates = _room.Members.Select(m => m.Suggestion).Where(s => s.Level != null).ToList();
            if ((!everybodyReady && !waitedLongEnough) || candidates.Count == 0)
            {
                return;
            }

            LevelSelection level = candidates[_random.Next(candidates.Count)].Level!;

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
