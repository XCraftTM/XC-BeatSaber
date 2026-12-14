#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SiraUtil.Logging;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Config;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// Shows the other players of the room as simple avatars (Phase 5). Bound once in the
    /// menu and once in levels; each instance owns the avatars of its scene.
    /// </summary>
    /// <remarks>
    /// Menu and level both use one shared rigid circle (<see cref="RingLayout"/>) so mutual
    /// gaze aligns without mirroring. Menu: front circle behind the menu screens (never behind
    /// the player). Level: the room's <see cref="PlayerLayout"/> (Lanes, Front or Gallery).
    /// </remarks>
    internal sealed class AvatarRenderer : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float StalePoseSec = 3f;

        // One attempt to create a game avatar normally takes well under 100 ms. An attempt that
        // fails or takes longer than this is given up and tried again.
        private const int GameAvatarTimeoutMs = 8000;
        private const int MaxGameAvatarAttempts = 3;

        private static readonly string[] ShaderCandidates = { "Custom/SimpleLit", "Custom/Glowing", "Unlit/Color", "Sprites/Default", "UI/Default" };

        private readonly MultiplayerSession _session;
        private readonly Game.Abstractions.IVanillaAvatars _gameAvatars;
        private readonly Game.Abstractions.ISaberModels _sabers;
        private readonly Game.Abstractions.ILaneNoteSource? _laneSource;
        private readonly Dictionary<int, LaneNotes> _laneNotes = new Dictionary<int, LaneNotes>();
        private readonly SiraLog _log;
        private readonly bool _inLevel;
        private readonly Dictionary<int, RemoteAvatar> _avatars = new Dictionary<int, RemoteAvatar>();
        private readonly Dictionary<int, PlayerLane> _lanes = new Dictionary<int, PlayerLane>();
        private readonly List<int> _remoteIds = new List<int>();
        private readonly List<int> _slotOrder = new List<int>();
        private readonly List<int> _missingIds = new List<int>();
        private Material? _material;
        private bool _active;

        public AvatarRenderer(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, Game.Abstractions.IVanillaAvatars gameAvatars,
            Game.Abstractions.ISaberModels sabers, SiraLog log, bool inLevel,
            [InjectOptional] Game.Abstractions.ILaneNoteSource? laneSource = null) : base(state)
        {
            _sabers = sabers;
            _laneSource = laneSource;
            _session = session;
            _gameAvatars = gameAvatars;
            _log = log;
            _inLevel = inLevel;
        }

        public void Tick()
        {
            RoomModel? room = _session.Room;
            Camera? viewer = Camera.main;
            bool spectating = _inLevel && _session.Round?.IsSpectating == true;
            if (!_active || room == null || viewer == null || !_session.Config.ShowAvatars
                || (spectating && _session.Config.HideSpectateAvatars))
            {
                Clear();
                return;
            }

            _remoteIds.Clear();
            _slotOrder.Clear();
            IReadOnlyList<RoomPlayer> players = room.Players;
            for (int i = 0; i < players.Count; i++)
            {
                int id = players[i].Info.PlayerId;
                _slotOrder.Add(id);
                if (id != room.LocalPlayerId)
                {
                    _remoteIds.Add(id);
                }
            }

            RemoveMissing(_remoteIds);
            int? target = _inLevel && _session.Round?.IsSpectating == true ? _session.Round.SpectateTargetId : (int?)null;
            int slot = 0;
            for (int i = 0; i < _remoteIds.Count; i++)
            {
                int id = _remoteIds[i];
                UpdateAvatar(room, id, id == target ? -1 : slot++, viewer.transform);
            }
        }

        protected override void OnModuleEnabled()
        {
            _active = true;
            if (_inLevel)
            {
                _session.NoteEventsReceived += OnNoteEvents;
            }
        }

        /// <summary>Lanes: every note of the others lights their lane in the note colour (red on mistakes).</summary>
        private void OnNoteEvents(int playerId, System.Collections.Generic.IReadOnlyList<NoteEvent> events)
        {
            if (!_session.Config.ShowOtherPlayersNotes || events.Count == 0 || !_lanes.TryGetValue(playerId, out PlayerLane? lane))
            {
                return;
            }

            if (_laneNotes.TryGetValue(playerId, out LaneNotes? notes))
            {
                notes.Add(events);   // their notes fly down the lane
            }

            // Always pulse the lane rails on the latest note hit/miss so cuts & misses pop visually.
            lane.Pulse(PlayerLane.ColorFor(events[events.Count - 1]));
        }

        protected override void OnModuleDisabled()
        {
            _session.NoteEventsReceived -= OnNoteEvents;
            _active = false;
            Clear();
            if (_material != null)
            {
                Object.Destroy(_material);
                _material = null;
            }
        }

        private void UpdateAvatar(RoomModel room, int playerId, int slot, Transform viewer)
        {
            bool fresh = room.Poses.TryGetValue(playerId, out (PlayerPose Pose, float ReceivedTime) sample)
                && Time.unscaledTime - sample.ReceivedTime < StalePoseSec;
            RoomPlayer? playerInfo = room.Players.FirstOrDefault(p => p.Info.PlayerId == playerId);
            string displayName = playerInfo != null ? playerInfo.Info.Name : room.NameOf(playerId);
            Platform platform = playerInfo?.Info.Platform ?? Platform.Unknown;
            int pingMs = room.RoundTripsMs.TryGetValue(playerId, out int rtt) ? rtt : 0;

            if (!_avatars.TryGetValue(playerId, out RemoteAvatar? avatar))
            {
                if (!fresh)
                {
                    return;
                }

                avatar = new RemoteAvatar(displayName, platform, pingMs, Material(), new Color(0.9f, 0.15f, 0.2f), new Color(0.15f, 0.4f, 1f), _inLevel);
                _avatars[playerId] = avatar;
                _log.Info($"Avatar created for {displayName} ({(_inLevel ? "level" : "menu")}).");
            }
            else
            {
                avatar.UpdateTag(displayName, platform, pingMs);
            }

            if (_gameAvatars.IsAvailable)
            {
                UpdateGameAvatar(room, playerId, avatar);
            }

            if (_inLevel)
            {
                avatar.AttachSabers(_sabers);
            }

            avatar.SetVisible(fresh);
            if (fresh)
            {
                (Vector3 position, Quaternion rotation) = Anchor(room, playerId, slot);
                avatar.SetAnchor(position, rotation);
                UpdateLane(room, playerId, avatar, slot >= 0);
                // Live side-by-side play uses real-time poses (no artificial 0.75s lag!).
                // ReplayDelaySec is applied only to the spectated player while spectating.
                PlayerPose pose = sample.Pose;
                bool isSpectateTarget = _inLevel && _session.Round?.IsSpectating == true && playerId == _session.Round.SpectateTargetId;
                // In POV mode, hide the watched player's head/body so it never clips the viewer's visor while keeping sabers visible!
                avatar.SetHeadAndBodyVisible(!(isSpectateTarget && _session.Config.SpectateView == SpectateViewMode.Pov));
                if (isSpectateTarget && room.TryGetDelayedPose(playerId, _session.Config.ReplayDelaySec, Time.unscaledTime, out PlayerPose delayed))
                {
                    pose = delayed;
                }

                avatar.Apply(pose, Time.deltaTime, viewer);
            }
        }

        /// <summary>
        /// Starts the player's game avatar right away: with their own look when they sent a usable one,
        /// otherwise with the default look (test bots, other clients). A look that arrives or changes
        /// later replaces the shown one in place.
        /// </summary>
        private void UpdateGameAvatar(RoomModel room, int playerId, RemoteAvatar avatar)
        {
            AvatarLook? ownLook = room.AvatarLooks.TryGetValue(playerId, out AvatarLook? sent) && _gameAvatars.CanShow(sent) ? sent : null;
            string name = room.NameOf(playerId);
            if (!avatar.HasGameAvatar && !avatar.GameAvatarLoading && avatar.GameAvatarAttempts < MaxGameAvatarAttempts)
            {
                avatar.BeginGameAvatarAttempt();
                if (ownLook != null)
                {
                    avatar.SetOwnLook(ownLook);
                    _ = AttachGameAvatarAsync(avatar, Task.FromResult<AvatarLook?>(ownLook), name, isDefaultLook: false);
                }
                else
                {
                    _ = AttachGameAvatarAsync(avatar, _gameAvatars.CreateRandomLookAsync(StableSeed(name)), name, isDefaultLook: true);
                }
            }
            else if (ownLook != null && !ReferenceEquals(avatar.OwnLook, ownLook))
            {
                avatar.SetOwnLook(ownLook);
                _log.Info($"Avatar look updated for {name} ({(_inLevel ? "level" : "menu")}).");
            }
        }

        /// <summary>
        /// FNV-1a over the UTF-8 bytes of the name: the same seed for the default look on every client.
        /// The Quest client (stableAvatarSeed) hashes the same bytes.
        /// </summary>
        private static int StableSeed(string name)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (byte b in System.Text.Encoding.UTF8.GetBytes(name))
                {
                    hash = (hash ^ b) * 16777619;
                }

                return (int)hash;
            }
        }

        /// <summary>FNV-1a (64 bit) of a look, as the Quest client logs it (hashAvatarLook): for comparing logs.</summary>
        private static ulong LookHash(AvatarLook look)
        {
            unchecked
            {
                ulong hash = 14695981039346656037UL;
                foreach ((uint TypeHash, byte[] Data) entry in look.Entries)
                {
                    hash = (hash ^ entry.TypeHash) * 1099511628211UL;
                    foreach (byte b in entry.Data)
                    {
                        hash = (hash ^ b) * 1099511628211UL;
                    }
                }

                return hash;
            }
        }

        private async Task AttachGameAvatarAsync(RemoteAvatar avatar, Task<AvatarLook?> lookTask, string name, bool isDefaultLook)
        {
            string where = _inLevel ? "level" : "menu";
            string shownName = isDefaultLook ? name + " (random look)" : name;
            try
            {
                AvatarLook? look = await lookTask;
                if (!_avatars.ContainsValue(avatar) || avatar.Root == null)
                {
                    return;   // removed while loading
                }

                if (look == null)
                {
                    _log.Warn($"Game avatar for {shownName} failed (attempt {avatar.GameAvatarAttempts}): no look available.");
                    return;
                }

                Task<Game.Abstractions.IAvatarView?> createTask = _gameAvatars.CreateAsync(look, avatar.Root);
                if (await Task.WhenAny(createTask, Task.Delay(GameAvatarTimeoutMs)) != createTask)
                {
                    if (avatar.GameAvatarAttempts < MaxGameAvatarAttempts)
                    {
                        _log.Warn($"Game avatar for {shownName} did not load within {GameAvatarTimeoutMs} ms (attempt {avatar.GameAvatarAttempts}); retrying.");
                        _ = DestroyWhenLoadedAsync(createTask);
                        return;
                    }

                    // Last attempt: keep waiting, it is attached if it ever arrives.
                    _log.Warn($"Game avatar for {shownName} is still loading after {GameAvatarTimeoutMs} ms (attempt {avatar.GameAvatarAttempts}, no retries left).");
                }

                Game.Abstractions.IAvatarView? view = await createTask;
                if (view == null)
                {
                    _log.Warn($"Game avatar for {shownName} failed (attempt {avatar.GameAvatarAttempts}): the game created none.");
                    return;
                }

                if (!_avatars.ContainsValue(avatar))
                {
                    view.Destroy();   // removed while loading
                    return;
                }

                avatar.AttachGameAvatar(view, look);
                _log.Info($"Game avatar shown for {shownName} ({where}).");
                if (isDefaultLook)
                {
                    _log.Info($"Default avatar look for {name}: hash {LookHash(look):x16}.");
                }
            }
            catch (System.Exception ex)
            {
                _log.Warn($"Game avatar for {shownName} failed (attempt {avatar.GameAvatarAttempts}): {ex.Message}");
            }
            finally
            {
                avatar.EndGameAvatarAttempt();
            }
        }

        /// <summary>The game cannot cancel an avatar it is creating: destroy an abandoned one when it arrives.</summary>
        private async Task DestroyWhenLoadedAsync(Task<Game.Abstractions.IAvatarView?> createTask)
        {
            try
            {
                (await createTask)?.Destroy();
            }
            catch (System.Exception ex)
            {
                _log.Debug($"Abandoned game avatar failed to load: {ex.Message}");
            }
        }

        private (Vector3, Quaternion) Anchor(RoomModel room, int playerId, int slot)
        {
            if (slot < 0)
            {
                // Watched player always stands centered ON the platform so their sabers slice the real notes!
                // SpectatorView moves the spectator's own camera rig around them (Right / Left / Back / POV).
                return (Vector3.zero, Quaternion.identity);
            }

            if (_inLevel)
            {
                // One shared rigid ring for everybody (see RingLayout), so mutual looks line up.
                return RingLayout.Anchor(_session.Config.ArenaLayout, _slotOrder, room.LocalPlayerId, playerId);
            }

            // Lobby: shared circle in front of the player behind the menu screens (never behind).
            return RingLayout.LobbyAnchor(_slotOrder, room.LocalPlayerId, playerId);
        }

        /// <summary>Lanes layout: each remote player gets a lane that flashes red on misses.</summary>
        private void UpdateLane(RoomModel room, int playerId, RemoteAvatar avatar, bool wanted)
        {
            wanted = wanted && _inLevel && _session.Config.ArenaLayout == PlayerLayout.Lanes;
            if (!_lanes.TryGetValue(playerId, out PlayerLane? lane))
            {
                if (!wanted)
                {
                    return;
                }

                lane = new PlayerLane(avatar.Root, Material());
                _lanes[playerId] = lane;
            }

            lane.SetVisible(wanted);
            lane.AlignWithLocalTrack();
            int misses = room.LiveScores.TryGetValue(playerId, out ScoreSnapshot? score) ? score.Misses : 0;
            if (!_session.Config.ShowOtherPlayersNotes)
            {
                misses = 0;   // option off: the lanes stay calm
            }

            if (wanted && lane.Update(misses))
            {
                _log.Info($"Lane of {room.NameOf(playerId)} flashed (miss {misses}).");
            }

            UpdateLaneNotes(room, playerId, lane, wanted);
        }

        /// <summary>
        /// Their notes fly down their lane when they play the same map as the local player
        /// (same level and difficulty); otherwise the lane only pulses.
        /// </summary>
        private void UpdateLaneNotes(RoomModel room, int playerId, PlayerLane lane, bool wanted)
        {
            int localOwner = _session.Round?.IsSpectating == true ? _session.Round.SpectateTargetId : room.LocalPlayerId;
            LevelSelection? own = room.SelectionFor(localOwner, _session.Round?.Selection);
            LevelSelection? theirs = room.SelectionFor(playerId, room.Selection);
            bool sameMap = own != null && theirs != null && own.Level.LevelId == theirs.Level.LevelId
                && own.Level.Characteristic == theirs.Level.Characteristic && own.Level.Difficulty == theirs.Level.Difficulty;
            wanted = wanted && sameMap && _laneSource != null && _session.Config.ShowOtherPlayersNotes;
            if (!_laneNotes.TryGetValue(playerId, out LaneNotes? notes))
            {
                if (!wanted)
                {
                    return;
                }

                notes = new LaneNotes(lane.Root, Material(), _laneSource!);
                _laneNotes[playerId] = notes;
                _log.Info($"Lane notes shown for {room.NameOf(playerId)}.");
            }

            notes.SetVisible(wanted);
            if (wanted)
            {
                // Side-by-side play uses a small 100 ms network buffer so remote blocks match live
                // swings & cuts closely; spectators already run delayed by ReplayDelaySec.
                const float LiveLaneBufferSec = 0.10f;
                float delay = _session.Round?.IsSpectating == true ? 0f : LiveLaneBufferSec;
                bool hadModels = notes.UsesGameModels;
                notes.Update(_laneSource!.SongTime - delay);
                if (!hadModels && notes.UsesGameModels)
                {
                    _log.Info($"Lane of {room.NameOf(playerId)} shows the game's note models.");
                }
            }
        }

        private Material Material()
        {
            if (_material != null)
            {
                return _material;
            }

            Shader? shader = ShaderCandidates.Select(Shader.Find).FirstOrDefault(s => s != null) ?? Shader.Find("Standard");
            _log.Info($"Avatar shader: {shader?.name ?? "none"}.");
            _material = shader != null ? new Material(shader) : new Material(Shader.Find("Hidden/InternalErrorShader"));
            return _material;
        }

        private void RemoveMissing(List<int> remoteIds)
        {
            _missingIds.Clear();
            foreach (int id in _avatars.Keys)
            {
                if (!remoteIds.Contains(id))
                {
                    _missingIds.Add(id);
                }
            }

            for (int i = 0; i < _missingIds.Count; i++)
            {
                int id = _missingIds[i];
                if (_laneNotes.TryGetValue(id, out LaneNotes? notes))
                {
                    notes.Destroy();
                    _laneNotes.Remove(id);
                }

                if (_lanes.TryGetValue(id, out PlayerLane? lane))
                {
                    lane.Destroy();
                    _lanes.Remove(id);
                }

                _avatars[id].Destroy();
                _avatars.Remove(id);
            }
        }

        private void Clear()
        {
            foreach (LaneNotes notes in _laneNotes.Values)
            {
                notes.Destroy();
            }

            foreach (PlayerLane lane in _lanes.Values)
            {
                lane.Destroy();
            }

            foreach (RemoteAvatar avatar in _avatars.Values)
            {
                avatar.Destroy();
            }

            _laneNotes.Clear();
            _lanes.Clear();
            _avatars.Clear();
        }
    }
}
