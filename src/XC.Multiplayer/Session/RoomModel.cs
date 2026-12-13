#nullable enable
using System.Collections.Generic;
using System.Linq;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;

namespace XC.Multiplayer.Session
{
    /// <summary>
    /// Client-side copy of the room, kept in sync from server packets. Read-only for
    /// the UI; only <see cref="MultiplayerSession"/> changes it.
    /// </summary>
    internal sealed class RoomModel
    {
        private readonly Dictionary<int, RoomPlayer> _players = new Dictionary<int, RoomPlayer>();
        private readonly List<RoomPlayer> _sortedPlayers = new List<RoomPlayer>();
        private readonly Dictionary<int, ScoreSnapshot> _liveScores = new Dictionary<int, ScoreSnapshot>();
        private readonly HashSet<int> _ruleViolators = new HashSet<int>();
        private readonly Dictionary<int, Suggestion> _suggestions = new Dictionary<int, Suggestion>();
        private readonly Dictionary<int, AvatarLook> _avatarLooks = new Dictionary<int, AvatarLook>();
        private readonly Dictionary<int, int> _roundTripsMs = new Dictionary<int, int>();
        private readonly Dictionary<int, PlayerOptions> _options = new Dictionary<int, PlayerOptions>();
        private const float PoseHistorySec = 3f;
        private readonly Dictionary<int, Queue<(PlayerPose, float)>> _poseHistory = new Dictionary<int, Queue<(PlayerPose, float)>>();
        private readonly Dictionary<int, int> _downloadPercent = new Dictionary<int, int>();
        private readonly Dictionary<int, (PlayerPose Pose, float ReceivedTime)> _poses = new Dictionary<int, (PlayerPose, float)>();

        internal RoomModel(RoomStatePacket state, int localPlayerId)
        {
            LocalPlayerId = localPlayerId;
            Code = state.RoomCode;
            VoiceToken = state.VoiceToken;
            Kind = state.Kind;
            Difficulties = state.Difficulties;
            StartStage = state.StartStage;
            CountdownEndServerMs = state.CountdownEndServerMs;
            PickerPlayerId = state.PickerPlayerId;
            Phase = state.Phase;
            AwaitingRoster = Phase == RoomPhase.Playing;
            HostPlayerId = state.HostPlayerId;
            Settings = state.Settings;
            Selection = state.Selection;
            RoundStartTimeServerMs = state.RoundStartTimeServerMs;
            ForbiddenModIds = state.ForbiddenModIds.ToList();
            _ruleViolators.UnionWith(state.RuleViolatorIds);
            foreach (RoomPlayer player in state.Players)
            {
                _players[player.Info.PlayerId] = player;
            }

            RebuildSortedPlayers();
        }

        public string Code { get; internal set; }

        /// <summary>Server-issued random token for the room's private voice channel (empty on older servers).</summary>
        public string VoiceToken { get; }

        /// <summary>Custom room (host) or Quick Play (server-run).</summary>
        public RoomKind Kind { get; }

        /// <summary>Allowed difficulties (Quick Play filter).</summary>
        public DifficultyMask Difficulties { get; }

        /// <summary>Start progress: waiting for map downloads, or the final lobby countdown.</summary>
        public StartStage StartStage { get; internal set; }

        /// <summary>True during the final lobby countdown (unready and leaving are blocked).</summary>
        public bool IsCountingDown => StartStage == StartStage.Countdown;

        /// <summary>Server time the current start stage ends, 0 if none.</summary>
        public long CountdownEndServerMs { get; internal set; }

        /// <summary>True for Quick Play rooms.</summary>
        public bool IsQuickPlay => Kind == RoomKind.QuickPlay;

        public int LocalPlayerId { get; }

        public RoomPhase Phase { get; internal set; }

        public int HostPlayerId { get; internal set; }

        public bool IsHost => HostPlayerId == LocalPlayerId;

        public RoomSettings Settings { get; internal set; }

        public LevelSelection? Selection { get; internal set; }

        /// <summary>Mods the room rules forbid (#5).</summary>
        public IReadOnlyList<string> ForbiddenModIds { get; internal set; } = new List<string>();

        /// <summary>Avatar look per player (game avatar data, for vanilla avatars).</summary>
        public IReadOnlyDictionary<int, AvatarLook> AvatarLooks => _avatarLooks;

        /// <summary>Player who chooses the level (host, or whose turn it is in RoundRobin/RandomPlayer).</summary>
        public int PickerPlayerId { get; internal set; }

        /// <summary>True if the local player may choose the level.</summary>
        public bool CanPick => IsHost || PickerPlayerId == LocalPlayerId;

        /// <summary>Own difficulty/modifiers per player (per-player options).</summary>
        public IReadOnlyDictionary<int, PlayerOptions> Options => _options;

        /// <summary>
        /// The level as <paramref name="playerId"/> plays it: the room's selection with the
        /// player's own difficulty/modifiers where the room allows them (never another song speed).
        /// </summary>
        public LevelSelection? SelectionFor(int playerId, LevelSelection? selection = null)
        {
            selection ??= Selection;
            if (selection == null || !_options.TryGetValue(playerId, out PlayerOptions? own))
            {
                return selection;
            }

            bool difficulty = Settings.PerPlayerDifficulty && own.HasDifficulty;
            bool modifiers = Settings.PerPlayerModifiers && own.HasModifiers;
            return !difficulty && !modifiers ? selection : new LevelSelection
            {
                Level = new LevelRef { LevelId = selection.Level.LevelId, Characteristic = selection.Level.Characteristic, Difficulty = difficulty ? own.Difficulty : selection.Level.Difficulty },
                SongName = selection.SongName,
                SongAuthor = selection.SongAuthor,
                Mapper = selection.Mapper,
                Modifiers = modifiers ? own.Modifiers : selection.Modifiers,
                SongSpeed = selection.SongSpeed,
            };
        }

        /// <summary>Map download progress per player (0–100), only while they download.</summary>
        public IReadOnlyDictionary<int, int> DownloadPercent => _downloadPercent;

        /// <summary>Round-trip time per player in milliseconds (server measured, every 2 s).</summary>
        public IReadOnlyDictionary<int, int> RoundTripsMs => _roundTripsMs;

        /// <summary>Current suggestion per player (level/modifiers for the host).</summary>
        public IReadOnlyDictionary<int, Suggestion> Suggestions => _suggestions;

        /// <summary>True if the player has a forbidden mod enabled.</summary>
        public bool ViolatesRules(int playerId) => _ruleViolators.Contains(playerId);

        /// <summary>Players taking part in the running round (from LoadLevel/LevelStart).</summary>
        public IReadOnlyList<int> CurrentParticipants { get; internal set; } = new List<int>();

        /// <summary>Start time of the running round (also known to non-participants), 0 if none.</summary>
        public long RoundStartTimeServerMs { get; internal set; }

        /// <summary>Players in join order (ids ascend with join time on the server), cached to avoid per-frame allocations.</summary>
        public IReadOnlyList<RoomPlayer> Players => _sortedPlayers;

        /// <summary>Number of players currently in the room.</summary>
        public int PlayerCount => _players.Count;

        public RoomPlayer? LocalPlayer => _players.TryGetValue(LocalPlayerId, out RoomPlayer? p) ? p : null;

        /// <summary>Latest live score per player of the running round.</summary>
        public IReadOnlyDictionary<int, ScoreSnapshot> LiveScores => _liveScores;

        /// <summary>Latest pose per remote player and the Unity time it arrived (avatars).</summary>
        public IReadOnlyDictionary<int, (PlayerPose Pose, float ReceivedTime)> Poses => _poses;

        /// <summary>Results of the last finished round, or null.</summary>
        public ResultsPacket? LastResults { get; internal set; }

        public string NameOf(int playerId) => _players.TryGetValue(playerId, out RoomPlayer? p) ? p.Info.Name : $"#{playerId}";

        internal void AddOrUpdate(RoomPlayer player)
        {
            _players[player.Info.PlayerId] = player;
            RebuildSortedPlayers();
        }

        internal void Remove(int playerId)
        {
            _players.Remove(playerId);
            _liveScores.Remove(playerId);
            _ruleViolators.Remove(playerId);
            _poses.Remove(playerId);
            _poseHistory.Remove(playerId);
            _suggestions.Remove(playerId);
            _avatarLooks.Remove(playerId);
            _roundTripsMs.Remove(playerId);
            _options.Remove(playerId);
            _downloadPercent.Remove(playerId);
            if (CurrentParticipants.Count > 0 && CurrentParticipants.Contains(playerId))
            {
                CurrentParticipants = CurrentParticipants.Where(id => id != playerId).ToList();
            }

            RebuildSortedPlayers();
        }

        internal void ApplyPlayerState(PlayerStateChangedPacket packet)
        {
            if (_players.TryGetValue(packet.PlayerId, out RoomPlayer? player))
            {
                player.IsReady = packet.IsReady;
                player.MapAvailability = packet.MapAvailability;
                if (packet.MapAvailability != MapAvailability.Downloading)
                {
                    _downloadPercent.Remove(packet.PlayerId);
                }

                if (packet.ViolatesRules)
                {
                    _ruleViolators.Add(packet.PlayerId);
                }
                else
                {
                    _ruleViolators.Remove(packet.PlayerId);
                }
            }
        }

        private void RebuildSortedPlayers()
        {
            _sortedPlayers.Clear();
            _sortedPlayers.AddRange(_players.Values);
            _sortedPlayers.Sort((a, b) => a.Info.PlayerId.CompareTo(b.Info.PlayerId));
        }

        internal void SetAvatarLook(int playerId, AvatarLook look) => _avatarLooks[playerId] = look;

        internal void SetRoundTrip(int playerId, int roundTripMs) => _roundTripsMs[playerId] = roundTripMs;

        internal void SetOptions(int playerId, PlayerOptions options) => _options[playerId] = options;

        internal void SetDownloadProgress(int playerId, int percent) => _downloadPercent[playerId] = percent;

        internal void SetSuggestion(int playerId, Suggestion suggestion)
        {
            if (suggestion.IsEmpty)
            {
                _suggestions.Remove(playerId);
            }
            else
            {
                _suggestions[playerId] = suggestion;
            }
        }

        internal bool AwaitingRoster { get; set; }

        internal void SetLiveScore(int playerId, ScoreSnapshot score)
        {
            _liveScores[playerId] = score;
            // Older servers omit LevelStart on mid-round room entry. Only actual scoring proves play.
            if (AwaitingRoster && Phase == RoomPhase.Playing && _players.ContainsKey(playerId)
                && !CurrentParticipants.Contains(playerId))
            {
                CurrentParticipants = CurrentParticipants.Concat(new[] { playerId }).ToList();
            }
        }

        internal void SetPose(int playerId, PlayerPose pose, float receivedTime)
        {
            _poses[playerId] = (pose, receivedTime);
            if (!_poseHistory.TryGetValue(playerId, out Queue<(PlayerPose, float)>? history))
            {
                history = new Queue<(PlayerPose, float)>();
                _poseHistory[playerId] = history;
            }

            history.Enqueue((pose, receivedTime));
            while (history.Count > 0 && receivedTime - history.Peek().Item2 > PoseHistorySec)
            {
                history.Dequeue();
            }
        }

        /// <summary>
        /// The pose of <paramref name="playerId"/> as it was <paramref name="delaySec"/> ago,
        /// linearly/spherically interpolated between the two bracketing pose frames around
        /// <c>now - delaySec</c>; false if there is no pose history.
        /// </summary>
        public bool TryGetDelayedPose(int playerId, float delaySec, float now, out PlayerPose pose)
        {
            pose = null!;
            if (!_poseHistory.TryGetValue(playerId, out Queue<(PlayerPose, float)>? history) || history.Count == 0)
            {
                return false;
            }

            float wanted = now - delaySec;
            PlayerPose? prevPose = null;
            float prevTime = 0f;
            PlayerPose? nextPose = null;
            float nextTime = 0f;

            foreach ((PlayerPose p, float t) in history)
            {
                if (t <= wanted)
                {
                    prevPose = p;
                    prevTime = t;
                }
                else
                {
                    nextPose = p;
                    nextTime = t;
                    break;
                }
            }

            if (prevPose == null)
            {
                // Buffer hasn't filled delaySec yet: return oldest sample.
                pose = nextPose!;
                return pose != null;
            }

            if (nextPose == null || nextTime - prevTime <= 1e-5f)
            {
                pose = prevPose;
                return true;
            }

            float alpha = (wanted - prevTime) / (nextTime - prevTime);
            if (alpha <= 0f)
            {
                pose = prevPose;
                return true;
            }

            if (alpha >= 1f)
            {
                pose = nextPose;
                return true;
            }

            pose = InterpolatePose(prevPose, nextPose, alpha);
            return true;
        }

        internal static PlayerPose InterpolatePose(PlayerPose from, PlayerPose to, float alpha) => new PlayerPose
        {
            Head = InterpolateTransform(from.Head, to.Head, alpha),
            LeftHand = InterpolateTransform(from.LeftHand, to.LeftHand, alpha),
            RightHand = InterpolateTransform(from.RightHand, to.RightHand, alpha),
        };

        private static float[] InterpolateTransform(float[] a, float[] b, float t)
        {
            float px = a[0] + (b[0] - a[0]) * t;
            float py = a[1] + (b[1] - a[1]) * t;
            float pz = a[2] + (b[2] - a[2]) * t;

            // Shortest-path spherical linear interpolation (Slerp) for rotation quaternions.
            float ax = a[3], ay = a[4], az = a[5], aw = a[6];
            float bx = b[3], by = b[4], bz = b[5], bw = b[6];
            float dot = ax * bx + ay * by + az * bz + aw * bw;
            if (dot < 0f)
            {
                dot = -dot;
                bx = -bx;
                by = -by;
                bz = -bz;
                bw = -bw;
            }

            float rx, ry, rz, rw;
            if (dot > 0.9995f)
            {
                rx = ax + (bx - ax) * t;
                ry = ay + (by - ay) * t;
                rz = az + (bz - az) * t;
                rw = aw + (bw - aw) * t;
            }
            else
            {
                float clampedDot = dot > 1f ? 1f : dot;
                double theta = System.Math.Acos(clampedDot);
                double sinTheta = System.Math.Sin(theta);
                float wa = (float)(System.Math.Sin((1.0 - t) * theta) / sinTheta);
                float wb = (float)(System.Math.Sin(t * theta) / sinTheta);
                rx = wa * ax + wb * bx;
                ry = wa * ay + wb * by;
                rz = wa * az + wb * bz;
                rw = wa * aw + wb * bw;
            }

            float norm = (float)System.Math.Sqrt(rx * rx + ry * ry + rz * rz + rw * rw);
            if (norm > 1e-6f)
            {
                float inv = 1f / norm;
                rx *= inv;
                ry *= inv;
                rz *= inv;
                rw *= inv;
            }
            else
            {
                rx = 0f;
                ry = 0f;
                rz = 0f;
                rw = 1f;
            }

            return new[] { px, py, pz, rx, ry, rz, rw };
        }

        internal void ClearLiveScores() => _liveScores.Clear();
    }
}
