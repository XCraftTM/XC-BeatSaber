#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Core.Config;
using XC.Core.Networking;
using XC.Multiplayer.Config;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Gameplay;
using XC.Protocol.Packets.Lobby;
using Zenject;

namespace XC.Multiplayer.Session
{
    /// <summary>
    /// App-wide multiplayer state: server connection, current room and round.
    /// Survives scene changes (menu ↔ level). All members are main-thread only.
    /// </summary>
    /// <remarks>
    /// Switching the module off leaves the room and disconnects (live toggle,
    /// docs/module-system.md). The UI and the round logic only talk to this class.
    /// </remarks>
    internal sealed class MultiplayerSession : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const string FallbackPlayerName = "Player";

        private readonly SiraLog _log;
        private readonly JsonConfigStore _configStore;
        private readonly MainThreadQueue _mainThread = new MainThreadQueue();
        private readonly ServerApiClient _api = new ServerApiClient();
        private readonly IPlatformUserModel? _platformUser;
        private readonly Game.Abstractions.IVanillaAvatars? _avatars;

        private XcConnection? _connection;
        private (string Code, string HostKey)? _pendingJoin;
        private UserInfo? _userInfo;

        public MultiplayerSession(IXcModuleState<MultiplayerModule> state, SiraLog log, JsonConfigStore configStore,
            [InjectOptional] IPlatformUserModel? platformUser, [InjectOptional] Game.Abstractions.IVanillaAvatars? avatars)
            : base(state)
        {
            _avatars = avatars;
            if (avatars != null)
            {
                avatars.LocalLookChanged += () => _ = SendAvatarLookAsync();
            }

            _log = log;
            _configStore = configStore;
            _platformUser = platformUser;
            Config = configStore.Load<MultiplayerConfig>(MultiplayerConfig.FileName);
            configStore.Save(MultiplayerConfig.FileName, Config);
        }

        /// <summary>Raised after any change the UI may want to show.</summary>
        public event Action? Changed;

        /// <summary>Raised when the server tells us to load a level we take part in.</summary>
        public event Action<ActiveRound>? RoundLoading;

        /// <summary>Raised when results arrived (the room is back in the lobby).</summary>
        public event Action<ResultsPacket>? ResultsReceived;

        /// <summary>Raised when the local player is back in the menu after a round level.</summary>
        public event Action? LevelEnded;

        /// <summary>True while a round level is running locally (between start and return to the menu).</summary>
        public bool IsInLevel { get; private set; }

        public MultiplayerConfig Config { get; }

        /// <summary>Writes <see cref="Config"/> to UserData/XC (after changes in the settings panel).</summary>
        public void SaveConfig() => _configStore.Save(MultiplayerConfig.FileName, Config);

        /// <summary>
        /// Mods XC can switch off itself (soft-disable adapters). They are not reported to
        /// the server, so they never block "ready"; XC neutralizes them when a room forbids them.
        /// </summary>
        public IReadOnlyList<string> SoftDisabledModIds { get; internal set; } = new List<string>();

        public SessionStatus Status { get; private set; } = SessionStatus.Offline;

        public RoomModel? Room { get; private set; }

        public ActiveRound? Round { get; private set; }

        /// <summary>Last error for display, or null.</summary>
        public string? LastError { get; private set; }

        public XcConnection? Connection => _connection;

        /// <summary>Estimated server time (valid while connected and synchronized).</summary>
        public long ServerTimeMs => _connection?.ServerTimeMs ?? 0;

        public void Tick()
        {
            _mainThread.Drain();
            _connection?.Poll();
        }

        /// <summary>Creates a room on the server and joins it as host.</summary>
        public void CreateRoom() => RunServerTask("create room", async () =>
        {
            (string code, string hostKey, int udpPort) = await _api.CreateRoomAsync(Config.ServerUrl).ConfigureAwait(false);
            _mainThread.Post(() => ConnectAndJoin(udpPort, code, hostKey));
        });

        /// <summary>Quick Play: joins (or lets the server create) an open Quick Play room for these difficulties.</summary>
        public void QuickPlay(DifficultyMask difficulties) => RunServerTask("start Quick Play", async () =>
        {
            (string code, int udpPort) = await _api.QuickPlayAsync(Config.ServerUrl, difficulties).ConfigureAwait(false);
            _mainThread.Post(() => ConnectAndJoin(udpPort, code, string.Empty));
        });

        /// <summary>Public rooms for the browser (HTTP, no connection needed).</summary>
        public System.Threading.Tasks.Task<System.Collections.Generic.List<PublicRoom>> GetPublicRoomsAsync() => _api.GetPublicRoomsAsync(Config.ServerUrl);

        /// <summary>Host: give the room a new code.</summary>
        public void RerollCode() => _connection?.Send(new RerollCodePacket());

        /// <summary>Joins an existing room by code.</summary>
        public void JoinRoom(string code) => RunServerTask("join room", async () =>
        {
            (int protocol, int udpPort) = await _api.GetStatusAsync(Config.ServerUrl).ConfigureAwait(false);
            if (protocol != ProtocolInfo.ProtocolVersion)
            {
                throw new InvalidOperationException($"Server speaks protocol {protocol}, this XC version {ProtocolInfo.ProtocolVersion}. Please update.");
            }

            _mainThread.Post(() => ConnectAndJoin(udpPort, code.Trim().ToUpperInvariant(), string.Empty));
        });

        /// <summary>Leaves the room and disconnects.</summary>
        public void Leave()
        {
            _pendingJoin = null;
            XcConnection? connection = _connection;
            if (connection != null)
            {
                // Disconnect() raises Disconnected synchronously; a deliberate leave is no
                // error, so the handlers go first (they also reset _connection).
                _connection = null;
                connection.Connected -= OnConnected;
                connection.Disconnected -= OnDisconnected;
                connection.PacketReceived -= OnPacket;
                connection.Send(new LeaveRoomPacket());
                connection.Disconnect();
                connection.Dispose();
            }

            Room = null;
            Round = null;
            SetStatus(SessionStatus.Offline);
        }

        public void SetReady(bool ready) => SendPlayerState(ready, Room?.LocalPlayer?.MapAvailability ?? MapAvailability.Unknown);

        /// <summary>
        /// Reports the map state. Custom rooms: ready needs the map. Quick Play: ready means
        /// "start when you like", so it stays while the picked map downloads (the server waits).
        /// </summary>
        public void ReportMapAvailability(MapAvailability availability) =>
            SendPlayerState(Room?.LocalPlayer?.IsReady == true
                && (availability == MapAvailability.Ready || (Room.Kind == RoomKind.QuickPlay && availability != MapAvailability.Unavailable)), availability);

        public void SelectLevel(LevelSelection selection) => _connection?.Send(new SelectLevelPacket { Selection = selection });

        /// <summary>Host only: asks the server to change the room settings (it clamps them).</summary>
        public void UpdateSettings(RoomSettings settings) => _connection?.Send(new RoomSettingsPacket { Settings = settings });

        /// <summary>Host: changes the room settings (sent only if something changed; the server confirms).</summary>
        public void ChangeSettings(Action<RoomSettings> change)
        {
            RoomSettings? current = Room?.Settings;
            if (current == null || Room?.IsHost != true)
            {
                return;
            }

            RoomSettings updated = current.Copy();
            change(updated);
            if (updated.ResultsTimeoutSec != current.ResultsTimeoutSec || updated.AllowScoreSubmission != current.AllowScoreSubmission
                || updated.IsPublic != current.IsPublic || updated.Layout != current.Layout || updated.MaxPlayers != current.MaxPlayers
                || updated.CountdownSec != current.CountdownSec || updated.SkipResults != current.SkipResults || updated.SongSelection != current.SongSelection
                || updated.PerPlayerDifficulty != current.PerPlayerDifficulty || updated.PerPlayerModifiers != current.PerPlayerModifiers)
            {
                UpdateSettings(updated);
                RememberRoomSettings(updated);
            }
        }

        /// <summary>Host only: sets the mods that are forbidden in the room (#5).</summary>
        public void UpdateRules(System.Collections.Generic.IEnumerable<string> forbiddenModIds)
        {
            var rules = new RoomRulesPacket();
            rules.ForbiddenModIds.AddRange(forbiddenModIds.Take(ProtocolInfo.MaxForbiddenMods));
            _connection?.Send(rules);
            Config.RoomForbiddenMods = rules.ForbiddenModIds.ToList();
            SaveConfig();
        }

        /// <summary>Keeps the host's choice for the next room he creates (not the public flag).</summary>
        private void RememberRoomSettings(RoomSettings settings)
        {
            RoomSettings remembered = settings.Copy();
            remembered.IsPublic = false;
            Config.RoomDefaults = remembered;
            SaveConfig();
        }

        /// <summary>
        /// A room we just created starts with the host's last settings and blocked mods. The
        /// server checks and clamps them like any other change.
        /// </summary>
        private void ApplyRememberedRoomSettings(RoomModel room)
        {
            if (Config.RoomDefaults is RoomSettings saved)
            {
                RoomSettings settings = room.Settings.Copy();
                settings.ResultsTimeoutSec = saved.ResultsTimeoutSec;
                settings.AllowScoreSubmission = saved.AllowScoreSubmission;
                settings.Layout = saved.Layout;
                settings.CountdownSec = saved.CountdownSec;
                settings.SkipResults = saved.SkipResults;
                settings.SongSelection = saved.SongSelection;
                settings.PerPlayerDifficulty = saved.PerPlayerDifficulty;
                settings.PerPlayerModifiers = saved.PerPlayerModifiers;
                UpdateSettings(settings);
                _log.Info("New room uses the last room settings.");
            }

            if (Config.RoomForbiddenMods is { Count: > 0 } mods)
            {
                var rules = new RoomRulesPacket();
                rules.ForbiddenModIds.AddRange(mods.Take(ProtocolInfo.MaxForbiddenMods));
                _connection?.Send(rules);
                _log.Info($"New room blocks the last blocked mods: {string.Join(", ", mods)}.");
            }
        }

        /// <summary>Suggests a level and/or modifiers to the host (replaces the own suggestion).</summary>
        public void Suggest(Suggestion suggestion) => _connection?.Send(new SuggestPacket { Suggestion = suggestion });

        /// <summary>Host only: removes a player from the room.</summary>
        public void Kick(int playerId) => _connection?.Send(new KickPlayerPacket { PlayerId = playerId });

        /// <summary>
        /// Watches the running round (#3) without taking part: the level runs locally at the
        /// shared position without notes; the server is not involved.
        /// </summary>
        public void Spectate()
        {
            RoomModel? room = Room;
            if (room?.Selection == null || room.Phase != RoomPhase.Playing || Round != null)
            {
                return;
            }

            // Someone who joined the room mid-round has not seen the participant list
            // (RoomState does not carry it); everybody else is the best guess until the
            // next LevelStart.
            List<int> participants = room.CurrentParticipants.Count > 0
                ? room.CurrentParticipants.ToList()
                : room.Players.Select(p => p.Info.PlayerId).Where(id => id != room.LocalPlayerId).ToList();
            if (participants.Count == 0)
            {
                return;
            }

            // Spectators run ReplayDelaySec behind the players: the watched player's note
            // events are there before their notes reach the spectator (buffer).
            long delayedStartMs = room.RoundStartTimeServerMs + (long)(Config.ReplayDelaySec * 1000f);
            float nowSec = (ServerTimeMs - delayedStartMs) / 1000f;
            Round = new ActiveRound(room.Selection, participants, allowScoreSubmission: false)
            {
                IsSpectating = true,
                SpectateTargetId = participants[0],
                StartTimeServerMs = delayedStartMs,
                JoinOffsetSec = System.Math.Max(0f, nowSec + Config.JumpInLoadBufferSec),
            };
            _log.Info($"Spectating {room.NameOf(Round.SpectateTargetId)} from {Round.JoinOffsetSec:F1} s.");
            NotifyChanged();
            RoundLoading?.Invoke(Round);
        }

        /// <summary>Switches the spectated player (+1 next, -1 previous).</summary>
        public void CycleSpectateTarget(int direction)
        {
            if (Round?.IsSpectating != true || Round.Participants.Count == 0)
            {
                return;
            }

            int index = Round.Participants.ToList().IndexOf(Round.SpectateTargetId);
            int count = Round.Participants.Count;
            Round.SpectateTargetId = Round.Participants[((index + direction) % count + count) % count];
            NotifyChanged();
        }

        /// <summary>Called when the local level ended; a spectator round ends with it.</summary>
        internal void EndSpectating()
        {
            if (Round?.IsSpectating == true)
            {
                Round = null;
                NotifyChanged();
            }
        }

        /// <summary>Joins the running round mid-song (#6).</summary>
        public void JoinRound() => _connection?.Send(new JoinRoundPacket());

        /// <summary>Own difficulty/modifiers for the room's level (used when the room allows per-player options).</summary>
        public void SetOwnOptions(PlayerOptions options) => _connection?.Send(new SetPlayerOptionsPacket { Options = options });

        /// <summary>Note events of another player (player id, events), for spectators and lanes.</summary>
        public event Action<int, IReadOnlyList<NoteEvent>>? NoteEventsReceived;

        /// <summary>Sends a batch of own note events (live replay).</summary>
        public void SendNoteEvents(IEnumerable<NoteEvent> events)
        {
            var packet = new NoteEventsPacket();
            packet.Events.AddRange(events);
            _connection?.Send(packet);
        }

        internal void HandleNoteEvents(PlayerNoteEventsPacket packet) => NoteEventsReceived?.Invoke(packet.PlayerId, packet.Events);

        /// <summary>The server asks this client to upload a map for others (hash, one-time token).</summary>
        public event Action<string, string>? MapUploadRequested;

        /// <summary>Answer to <see cref="RequestMapShare"/>: hash and whether it can be downloaded.</summary>
        public event Action<string, bool>? MapShareStatusReceived;

        /// <summary>Asks the server to get the room's map from a player who has it (not on BeatSaver).</summary>
        public void RequestMapShare(string hash) => _connection?.Send(new RequestMapSharePacket { Hash = hash });

        /// <summary>HTTP access to the server (map sharing).</summary>
        internal ServerApiClient Api => _api;

        internal void HandleMapUploadRequest(UploadMapSharePacket request) => MapUploadRequested?.Invoke(request.Hash, request.Token);

        internal void HandleMapShareStatus(MapShareStatusPacket status) => MapShareStatusReceived?.Invoke(status.Hash, status.Available);

        /// <summary>Runs <paramref name="action"/> on the Unity main thread (next session tick).</summary>
        public void RunOnMainThread(Action action) => _mainThread.Post(action);

        /// <summary>Own map download progress (0–100): shown locally and sent to the others.</summary>
        public void ReportDownloadProgress(int percent)
        {
            percent = System.Math.Max(0, System.Math.Min(100, percent));
            Room?.SetDownloadProgress(Room.LocalPlayerId, percent);
            _connection?.Send(new MapProgressPacket { Percent = (byte)percent });
            NotifyChanged();
        }

        public void StartRound(bool force) => _connection?.Send(new StartRequestPacket { Force = force });

        public void SendLevelLoaded(bool success) => _connection?.Send(new LevelLoadedPacket { Success = success });

        public void SendPose(PlayerPose pose) => _connection?.Send(new PoseUpdatePacket { Pose = pose });

        public void SendScore(ScoreSnapshot score) => _connection?.Send(new ScoreUpdatePacket { Score = score });

        /// <summary>Sends the final result once per round.</summary>
        public void SendLevelFinished(PlayerResult result)
        {
            if (Round == null || Round.ResultSent)
            {
                return;
            }

            Round.ResultSent = true;
            _connection?.Send(new LevelFinishedPacket { Result = result });
        }

        /// <summary>Called by the round launcher around the local level.</summary>
        internal void SetInLevel(bool inLevel)
        {
            IsInLevel = inLevel;
            if (!inLevel)
            {
                LevelEnded?.Invoke();
            }
        }

        protected override void OnModuleEnabled() => _ = RefreshUserInfoAsync();

        protected override void OnModuleDisabled() => Leave();

        private void SendPlayerState(bool ready, MapAvailability availability) =>
            _connection?.Send(new SetPlayerStatePacket { IsReady = ready, MapAvailability = availability });

        private void RunServerTask(string what, Func<Task> work)
        {
            LastError = null;
            SetStatus(SessionStatus.Connecting);
            Task.Run(async () =>
            {
                try
                {
                    await work().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _mainThread.Post(() => Fail($"Could not {what}: {ex.Message}"));
                }
            });
        }

        private void ConnectAndJoin(int udpPort, string code, string hostKey)
        {
            Leave();
            SetStatus(SessionStatus.Connecting);
            _pendingJoin = (code, hostKey);
            _connection = new XcConnection(new SiraNetworkLog(_log));
            _connection.Connected += OnConnected;
            _connection.Disconnected += OnDisconnected;
            _connection.PacketReceived += OnPacket;
            _connection.Connect(new Uri(Config.ServerUrl).Host, udpPort, BuildHello());
        }

        private HelloPacket BuildHello()
        {
            var hello = new HelloPacket
            {
                ProtocolVersion = ProtocolInfo.ProtocolVersion,
                ModVersion = typeof(MultiplayerSession).Assembly.GetName().Version?.ToString(3) ?? "0.0.0",
                UserId = _userInfo?.platformUserId ?? string.Empty,
                UserName = Truncate(_userInfo?.userName ?? FallbackPlayerName, ProtocolInfo.MaxPlayerNameLength),
                Platform = _userInfo?.platform switch
                {
                    UserInfo.Platform.Steam => Platform.Steam,
                    UserInfo.Platform.Oculus => Platform.Oculus,
                    _ => Platform.Unknown,
                },
            };
            hello.Capabilities.Add("XC.Multiplayer");
            return hello;
        }

        private void OnConnected()
        {
            // Room rules (#5) need to know our mods; sent before joining so the
            // server can evaluate us right away.
            var mods = new ClientModsPacket();
            mods.ModIds.AddRange(IPA.Loader.PluginManager.EnabledPlugins.Select(p => p.Id)
                .Where(id => id.Length <= ProtocolInfo.MaxModIdLength)
                .Where(id => !SoftDisabledModIds.Contains(id, StringComparer.OrdinalIgnoreCase))
                .Take(ClientModsPacket.MaxMods));
            _connection?.Send(mods);
            _ = SendAvatarLookAsync();

            if (_pendingJoin is (string code, string hostKey))
            {
                _connection?.Send(new JoinRoomPacket { RoomCode = code, HostKey = hostKey });
            }
        }

        private void OnDisconnected(ErrorPacket? reason)
        {
            _connection = null;
            Room = null;
            Round = null;
            Fail(reason == null ? "Disconnected from the server." : $"Disconnected: {reason.Message}");
        }

        private void OnPacket(IXcPacket packet)
        {
            try
            {
                SessionPacketHandler.Apply(this, packet);
            }
            catch (Exception ex)
            {
                State.ReportFailure($"handling {packet.Id}", ex);
            }
        }

        internal void HandleRoomState(RoomStatePacket state)
        {
            // A host key means we created this room (CreateRoom), not joined someone else's.
            bool createdByUs = _pendingJoin is (_, string hostKey) && hostKey.Length > 0;
            _pendingJoin = null;
            Room = new RoomModel(state, _connection?.PlayerId ?? 0);
            _log.Info($"Joined room {state.RoomCode} with {state.Players.Count} player(s).");
            if (createdByUs && Room.IsHost && !Room.IsQuickPlay)
            {
                ApplyRememberedRoomSettings(Room);
            }

            SetStatus(SessionStatus.InRoom);
        }

        internal void HandleLoadLevel(LoadLevelPacket load)
        {
            if (Room == null)
            {
                return;
            }

            // Must be checked before the phase is overwritten below.
            bool joiningRunningRound = Room.Phase == RoomPhase.Playing && Room.RoundStartTimeServerMs > 0;
            bool participating = load.ParticipantIds.Contains(Room.LocalPlayerId);
            Room.CurrentParticipants = load.ParticipantIds.ToList();
            if (!joiningRunningRound)
            {
                Room.Phase = RoomPhase.Loading;
                Room.LastResults = null;
                Room.ClearLiveScores();
            }
            Round = participating ? new ActiveRound(load.Selection, load.ParticipantIds.ToList(), load.AllowScoreSubmission) : null;
            if (Round != null && joiningRunningRound)
            {
                // Start a bit ahead of the current position so loading does not make us late.
                float nowSec = (ServerTimeMs - Room.RoundStartTimeServerMs) / 1000f;
                Round.JoinOffsetSec = System.Math.Max(0f, nowSec + Config.JumpInLoadBufferSec);
                _log.Info($"Joining the running round at {Round.JoinOffsetSec:F1} s.");
            }
            NotifyChanged();
            if (Round != null)
            {
                RoundLoading?.Invoke(Round);
            }
        }

        internal void HandleLevelStart(LevelStartPacket start)
        {
            if (Room != null)
            {
                Room.Phase = RoomPhase.Playing;
                Room.RoundStartTimeServerMs = start.StartTimeServerMs;
                Room.CurrentParticipants = start.ParticipantIds.ToList();
            }

            if (Round != null && !Round.IsSpectating)
            {
                Round.Participants = start.ParticipantIds.ToList();
                Round.StartTimeServerMs = start.StartTimeServerMs;
                _log.Info($"Round starts in {start.StartTimeServerMs - ServerTimeMs} ms.");
            }

            NotifyChanged();
        }

        internal void HandleResults(ResultsPacket results)
        {
            if (Room != null)
            {
                Room.Phase = RoomPhase.Lobby;
                Room.LastResults = results;
            }

            Round = null;
            NotifyChanged();
            ResultsReceived?.Invoke(results);
        }

        internal void HandleError(ErrorPacket error)
        {
            _log.Warn($"Server error {error.Code}: {error.Message}");
            LastError = $"{error.Code}: {error.Message}";
            if (error.Code == ErrorCode.Kicked || error.Code == ErrorCode.RoomNotFound)
            {
                Room = null;
                Status = _connection != null ? SessionStatus.Connecting : SessionStatus.Offline;
            }

            NotifyChanged();
        }

        internal void NotifyChanged() => Changed?.Invoke();

        private void SetStatus(SessionStatus status)
        {
            Status = status;
            NotifyChanged();
        }

        private void Fail(string message)
        {
            _log.Warn(message);
            LastError = message;
            Status = SessionStatus.Offline;
            NotifyChanged();
        }

        /// <summary>Sends the local avatar look so others can show the game avatar (vanilla look).</summary>
        private async Task SendAvatarLookAsync()
        {
            if (_avatars == null || !_avatars.IsAvailable || _connection == null)
            {
                return;
            }

            try
            {
                AvatarLook? look = await _avatars.GetLocalLookAsync();
                if (look != null && look.Entries.Count > 0)
                {
                    _connection?.Send(new SetAvatarLookPacket { Look = look });
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not read the own avatar: {ex.Message}");
            }
        }

        private async Task RefreshUserInfoAsync()
        {
            if (_platformUser == null)
            {
                return;
            }

            try
            {
                _userInfo = await _platformUser.GetUserInfo(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not read the platform user: {ex.Message}");
            }
        }

        private static string Truncate(string text, int maxLength) => text.Length <= maxLength ? text : text.Substring(0, maxLength);
    }
}
