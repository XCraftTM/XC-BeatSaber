#nullable enable
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using XC.Server.Configuration;
using XC.Protocol.Models;
using XC.Server.Hub;

namespace XC.Server.Rooms
{
    /// <summary>All rooms of the server, indexed by code. Not thread-safe (hub lock).</summary>
    internal sealed class RoomRegistry
    {
        // Retries before giving up on finding a free code. With 31^5 ≈ 28 million
        // codes and at most a few hundred rooms, a collision is practically impossible.
        private const int MaxCodeAttempts = 20;
        private const int MillisecondsPerSecond = 1000;

        // Player list pings: often enough to be useful, rare enough to be free.
        private const long PingBroadcastIntervalMs = 2000;

        private long _nextPingBroadcastMs;

        private readonly Dictionary<string, Room> _rooms = new Dictionary<string, Room>();
        private readonly XcServerOptions _options;
        private readonly IPacketSink _sink;
        private readonly ILoggerFactory _loggerFactory;
        private readonly ILogger _logger;

        public RoomRegistry(XcServerOptions options, IPacketSink sink, ILoggerFactory loggerFactory)
        {
            _options = options;
            _sink = sink;
            _loggerFactory = loggerFactory;
            _logger = loggerFactory.CreateLogger<RoomRegistry>();
        }

        /// <summary>Number of rooms.</summary>
        public int Count => _rooms.Count;

        /// <summary>All rooms.</summary>
        public IEnumerable<Room> All => _rooms.Values;

        /// <summary>Creates an empty room, or returns null if the server is full.</summary>
        public Room? Create(long nowMs, RoomKind kind = RoomKind.Custom, DifficultyMask difficulties = DifficultyMask.All)
        {
            if (_rooms.Count >= _options.MaxRooms)
            {
                return null;
            }

            string? code = FreeCode();
            if (code == null)
            {
                return null;
            }

            var room = new Room(code, RoomCodeGenerator.CreateHostKey(), nowMs, _options, _sink, _loggerFactory.CreateLogger<Room>(), kind, difficulties);
            _rooms[code] = room;
            _logger.LogInformation("Room {Code} created ({Kind}, {Count} room(s)).", code, kind, _rooms.Count);
            return room;
        }

        /// <summary>
        /// Quick Play: an open Quick Play room with exactly this difficulty filter and a free
        /// seat (lobby phase preferred), or a new one. Null if the server is full.
        /// </summary>
        public Room? FindOrCreateQuickPlay(DifficultyMask difficulties, long nowMs)
        {
            Room? open = _rooms.Values
                .Where(r => r.Kind == RoomKind.QuickPlay && r.Difficulties == difficulties && r.Members.Count < r.Settings.MaxPlayers)
                .OrderBy(r => r.Phase == RoomPhase.Lobby ? 0 : 1)
                .ThenByDescending(r => r.Members.Count)
                .FirstOrDefault();
            return open ?? Create(nowMs, RoomKind.QuickPlay, difficulties);
        }

        /// <summary>Gives a room a new code; the old one stops working. False if no code was free.</summary>
        public bool Reroll(Room room)
        {
            string? code = FreeCode();
            if (code == null)
            {
                return false;
            }

            _rooms.Remove(room.Code);
            _rooms[code] = room;
            room.ChangeCode(code);
            return true;
        }

        private string? FreeCode()
        {
            for (int attempt = 0; attempt < MaxCodeAttempts; attempt++)
            {
                string code = RoomCodeGenerator.CreateRoomCode();
                if (!_rooms.ContainsKey(code))
                {
                    return code;
                }
            }

            return null;
        }

        /// <summary>Finds a room by code (case-insensitive).</summary>
        public Room? Find(string code)
        {
            _rooms.TryGetValue(code.Trim().ToUpperInvariant(), out Room? room);
            return room;
        }

        /// <summary>Runs room timeouts and deletes rooms that stayed empty too long.</summary>
        public void Tick(long nowMs)
        {
            bool pingsDue = nowMs >= _nextPingBroadcastMs;
            if (pingsDue)
            {
                _nextPingBroadcastMs = nowMs + PingBroadcastIntervalMs;
            }

            foreach (Room room in _rooms.Values)
            {
                room.Tick(nowMs);
                if (pingsDue)
                {
                    room.BroadcastPings();
                }
            }

            long timeoutMs = (long)_options.EmptyRoomTimeoutSec * MillisecondsPerSecond;
            List<string> expired = _rooms.Values
                .Where(r => r.EmptySinceMs != null && nowMs - r.EmptySinceMs.Value >= timeoutMs)
                .Select(r => r.Code)
                .ToList();

            foreach (string code in expired)
            {
                _rooms.Remove(code);
                _logger.LogInformation("Room {Code} removed (empty).", code);
            }
        }
    }
}
