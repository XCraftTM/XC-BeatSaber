#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Core.Config;
using XC.Core.Errors;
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
        private readonly ServerApiClient _api;
        private readonly IXcRoomContext? _roomContext;
        private readonly IXcServerSettings? _serverSettings;
        private readonly IXcErrorNotifier? _errors;
        private readonly Game.Abstractions.IPlatformUserSource? _platformUser;
        private readonly Game.Abstractions.IVanillaAvatars? _avatars;

        private XcConnection? _connection;
        private (string Code, string HostKey)? _pendingJoin;
        private bool _pendingHostDefaultsApply;
        private Game.Abstractions.PlatformUserIdentity? _userInfo;
        private int _connectAttemptId;
        private long _loadDeadlineMs;

        public MultiplayerSession(IXcModuleState<MultiplayerModule> state, SiraLog log, JsonConfigStore configStore, ServerApiClient api,
            [InjectOptional] IXcRoomContext? roomContext,
            [InjectOptional] IXcServerSettings? serverSettings,
            [InjectOptional] IXcErrorNotifier? errors,
            [InjectOptional] Game.Abstractions.IPlatformUserSource? platformUser, [InjectOptional] Game.Abstractions.IVanillaAvatars? avatars)
            : base(state)
        {
            _api = api;
            _roomContext = roomContext;
            _serverSettings = serverSettings;
            _errors = errors;
            _avatars = avatars;
            _log = log;
            _configStore = configStore;
            _platformUser = platformUser;
            Config = configStore.Load<MultiplayerConfig>(MultiplayerConfig.FileName);
            MigrateTimingConfig(Config);
            if (_serverSettings != null)
            {
                _serverSettings.SeedFromLegacyUrlIfDefault(Config.ServerUrl);
                if (!string.Equals(Config.ServerUrl, _serverSettings.ServerUrl, StringComparison.Ordinal))
                {
                    Config.ServerUrl = _serverSettings.ServerUrl;
                }

                _serverSettings.ServerUrlChanged += OnSharedServerUrlChanged;
            }

            configStore.Save(MultiplayerConfig.FileName, Config);
        }

        private static void MigrateTimingConfig(MultiplayerConfig config)
        {
            // Migrate legacy un-tuned defaults from older XC configs to the snappier timings.
            if (Math.Abs(config.ReplayDelaySec - 0.75f) < 0.001f)
            {
                config.ReplayDelaySec = 0.35f;
            }

            if (Math.Abs(config.JumpInLoadBufferSec - 6f) < 0.001f)
            {
                config.JumpInLoadBufferSec = 1.5f;
            }

            config.ReplayDelaySec = Math.Max(0.1f, Math.Min(1.5f, float.IsNaN(config.ReplayDelaySec) ? 0.35f : config.ReplayDelaySec));
            config.JumpInLoadBufferSec = Math.Max(0.5f, Math.Min(4.0f, float.IsNaN(config.JumpInLoadBufferSec) ? 1.5f : config.JumpInLoadBufferSec));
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

        /// <summary>Updates the Multiplayer server URL and syncs it to shared <see cref="IXcServerSettings"/>.</summary>
        public void SetServerUrl(string url)
        {
            string trimmed = (url ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(trimmed))
            {
                trimmed = CoreConfig.DefaultServerUrl;
            }

            if (!string.Equals(Config.ServerUrl, trimmed, StringComparison.Ordinal))
            {
                Config.ServerUrl = trimmed;
                SaveConfig();
                NotifyChanged();
            }

            _serverSettings?.SetServerUrl(trimmed);
        }

        private void OnSharedServerUrlChanged(string newUrl)
        {
            if (string.Equals(Config.ServerUrl, newUrl, StringComparison.Ordinal))
            {
                return;
            }

            Config.ServerUrl = newUrl;
            SaveConfig();
            NotifyChanged();
        }

        /// <summary>
        /// Mods XC can switch off itself (soft-disable adapters). They are not reported to
        /// the server, so they never block "ready"; XC neutralizes them when a room forbids them.
        /// </summary>
        public IReadOnlyList<string> SoftDisabledModIds { get; internal set; } = new List<string>();

        public SessionStatus Status { get; private set; } = SessionStatus.Offline;

        public RoomModel? Room { get; private set; }

        public ActiveRound? Round { get; private set; }

        /// <summary>Short header describing the last disconnect or error (e.g. "Kicked by Host"), or null.</summary>
        public string? LastDisconnectTitle { get; private set; }

        /// <summary>Last error for display, or null.</summary>
        public string? LastError { get; private set; }

        /// <summary>True when a kick, ban, or timeout ended the session so an active level should return to the menu.</summary>
        public bool ForcedDisconnect { get; private set; }

        /// <summary>Clears the displayed disconnect title/error after the user acknowledges the status screen.</summary>
        public void ClearLastError()
        {
            LastDisconnectTitle = null;
            LastError = null;
            ForcedDisconnect = false;
        }

        public XcConnection? Connection => _connection;

        /// <summary>Estimated server time (valid while connected and synchronized).</summary>
        public long ServerTimeMs => _connection?.ServerTimeMs ?? 0;

        public void Tick()
        {
            _mainThread.Drain(ex => _log.Warn($"Main-thread action failed: {ex.Message}"));
            _connection?.Poll();
            if (Round is { IsSpectating: false, StartTimeServerMs: null } && _loadDeadlineMs > 0
                && ServerTimeMs > _loadDeadlineMs + 2000)
            {
                CancelLocalLoad("Server did not confirm the load in time.");
            }
        }

        /// <summary>Test the configured server without interfering with an existing user or room.</summary>
        public async Task<string> ProbeServerAsync(bool enet, CancellationToken token)
        {
            string url = Config.ServerUrl;
            var (protocol, port) = await _api.GetStatusAsync(url);
            token.ThrowIfCancellationRequested();
            if (protocol != ProtocolInfo.ProtocolVersion) return "Incompatible protocol";
            if (!enet) return $"REST OK · Protocol {protocol} · UDP {port}";

            // Stay on the Unity synchronization context, like the regular connection.
            using var probe = new XcConnection(new SiraNetworkLog(_log));
            var hello = BuildHello();
            hello.UserId = "probe-" + Guid.NewGuid().ToString("N");
            hello.UserName = "PCProbe";
            probe.Connect(new Uri(url).Host, port, hello);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 5000)
            {
                token.ThrowIfCancellationRequested();
                probe.Poll();
                if (probe.State == ConnectionState.Connected)
                {
                    probe.Disconnect();
                    return $"ENet OK · UDP {port}";
                }
                if (probe.State == ConnectionState.Disconnected) return "ENet disconnected";
                await Task.Delay(20, token);
            }

            return "ENet timed out";
        }

        /// <summary>Creates a room on the server and joins it as host.</summary>
        public void CreateRoom() => RunServerTask("create room", async attempt =>
        {
            (string code, string hostKey, int udpPort) = await _api.CreateRoomAsync(Config.ServerUrl).ConfigureAwait(false);
            _mainThread.Post(() => ConnectAndJoinIfCurrent(attempt, udpPort, code, hostKey));
        });

        /// <summary>Quick Play: joins (or lets the server create) an open Quick Play room for these difficulties.</summary>
        public void QuickPlay(DifficultyMask difficulties) => RunServerTask("start Quick Play", async attempt =>
        {
            (string code, int udpPort) = await _api.QuickPlayAsync(Config.ServerUrl, difficulties).ConfigureAwait(false);
            _mainThread.Post(() => ConnectAndJoinIfCurrent(attempt, udpPort, code, string.Empty));
        });

        /// <summary>Public rooms for the browser (HTTP, no connection needed).</summary>
        public System.Threading.Tasks.Task<System.Collections.Generic.List<PublicRoom>> GetPublicRoomsAsync() => _api.GetPublicRoomsAsync(Config.ServerUrl);

        /// <summary>Host: give the room a new code.</summary>
        public void RerollCode() => _connection?.Send(new RerollCodePacket());

        /// <summary>Joins an existing room by code.</summary>
        public void JoinRoom(string code) => RunServerTask("join room", async attempt =>
        {
            (int protocol, int udpPort) = await _api.GetStatusAsync(Config.ServerUrl).ConfigureAwait(false);
            if (protocol != ProtocolInfo.ProtocolVersion)
            {
                throw new InvalidOperationException($"Server speaks protocol {protocol}, this XC version {ProtocolInfo.ProtocolVersion}. Please update.");
            }

            _mainThread.Post(() => ConnectAndJoinIfCurrent(attempt, udpPort, code.Trim().ToUpperInvariant(), string.Empty));
        });

        /// <summary>Leaves the room and disconnects.</summary>
        public void Leave()
        {
            _connectAttemptId++;
            _pendingJoin = null;
            _pendingHostDefaultsApply = false;
            CloseConnection(sendLeave: true);
            Room = null;
            Round = null;
            WantsSpectate = false;
            ClearLastError();
            _roomContext?.SetRoom(null);
            SetStatus(SessionStatus.Offline);
        }

        private void CloseConnection(bool sendLeave)
        {
            XcConnection? connection = _connection;
            if (connection == null)
            {
                return;
            }

            // Disconnect() raises Disconnected synchronously; detach handlers first.
            _connection = null;
            connection.Connected -= OnConnected;
            connection.Disconnected -= OnDisconnected;
            connection.PacketReceived -= OnPacket;
            if (sendLeave)
            {
                connection.Send(new LeaveRoomPacket());
                connection.Disconnect();
            }

            connection.Dispose();
        }

        /// <summary>True when the player wants to spectate the active/next round instead of playing.</summary>
        public bool WantsSpectate { get; private set; }

        /// <summary>Sets the local spectate preference. Blocked when map requirements are missing.</summary>
        public void SetWantsSpectate(bool wantsSpectate)
        {
            RoomModel? room = Room;
            if (wantsSpectate && room?.LocalPlayer?.MapAvailability == MapAvailability.MissingMods)
            {
                wantsSpectate = false;
            }

            if (WantsSpectate == wantsSpectate)
            {
                if (wantsSpectate && room?.Phase == RoomPhase.Playing && Round == null && !IsInLevel)
                {
                    Spectate();
                }

                return;
            }

            WantsSpectate = wantsSpectate;
            if (wantsSpectate && room != null)
            {
                if (room.Phase == RoomPhase.Lobby && !room.IsHost && room.LocalPlayer?.IsReady == true)
                {
                    SetReady(false);
                }
                else if (room.Phase == RoomPhase.Playing && Round == null && !IsInLevel)
                {
                    Spectate();
                }
            }

            NotifyChanged();
        }

        /// <summary>Explicitly saves the current custom room's settings and blocked mods as host defaults.</summary>
        public void SaveCurrentRoomAsDefaults()
        {
            RoomModel? room = Room;
            if (room == null || !room.IsHost || room.IsQuickPlay)
            {
                return;
            }

            Config.RoomDefaults = HostRoomSettingsMemory.SanitizeForStorage(room.Settings);
            Config.RoomForbiddenMods = HostRoomSettingsMemory.NormalizeForbiddenMods(room.ForbiddenModIds);
            SaveConfig();
            NotifyChanged();
        }

        /// <summary>Updates the local player's personal in-level arena layout (Front / Lanes / Gallery).</summary>
        public void SetArenaLayout(PlayerLayout layout)
        {
            if (Config.ArenaLayout == layout)
            {
                return;
            }

            Config.ArenaLayout = layout;
            SaveConfig();
            NotifyChanged();
        }

        public void SetReady(bool ready) => SendPlayerState(ready, Room?.LocalPlayer?.MapAvailability ?? MapAvailability.Unknown);

        /// <summary>
        /// Reports the map state while keeping the player's Ready toggle sticky across song changes,
        /// downloads, and rounds in custom rooms (Quick Play still drops ready when a map cannot be played).
        /// </summary>
        public void ReportMapAvailability(MapAvailability availability)
        {
            if (availability == MapAvailability.MissingMods && WantsSpectate)
            {
                WantsSpectate = false;
            }

            bool keepReady = Room?.LocalPlayer?.IsReady == true
                && (Room.Kind != RoomKind.QuickPlay
                    || (availability != MapAvailability.Unavailable && availability != MapAvailability.MissingMods));
            SendPlayerState(keepReady, availability);
        }

        public void SelectLevel(LevelSelection selection) => _connection?.Send(new SelectLevelPacket { Selection = selection });

        /// <summary>Host only: asks the server to change the room settings (it clamps them).</summary>
        public void UpdateSettings(RoomSettings settings) => _connection?.Send(new RoomSettingsPacket { Settings = settings });

        /// <summary>Host: changes the room settings (sent only if something changed; the server confirms).</summary>
        public void ChangeSettings(Action<RoomSettings> change)
        {
            RoomModel? room = Room;
            RoomSettings? current = room?.Settings;
            if (room == null || current == null || !room.IsHost)
            {
                return;
            }

            RoomSettings updated = current.Copy();
            change(updated);
            bool rememberedChanged = HostRoomSettingsMemory.HasRememberedFieldsChanged(current, updated);
            if (rememberedChanged || updated.IsPublic != current.IsPublic || updated.MaxPlayers != current.MaxPlayers)
            {
                UpdateSettings(updated);
                if (rememberedChanged && !room.IsQuickPlay)
                {
                    Config.RoomDefaults = HostRoomSettingsMemory.SanitizeForStorage(updated);
                    SaveConfig();
                }
            }
        }

        /// <summary>Host only: sets the mods that are forbidden in the room (#5).</summary>
        public void UpdateRules(System.Collections.Generic.IEnumerable<string> forbiddenModIds)
        {
            RoomModel? room = Room;
            if (room == null || !room.IsHost)
            {
                return;
            }

            List<string> normalized = HostRoomSettingsMemory.NormalizeForbiddenMods(forbiddenModIds);
            var rules = new RoomRulesPacket();
            rules.ForbiddenModIds.AddRange(normalized);
            _connection?.Send(rules);
            if (!room.IsQuickPlay)
            {
                Config.RoomForbiddenMods = normalized;
                SaveConfig();
            }
        }

        private void TryApplyPendingHostDefaults()
        {
            RoomModel? room = Room;
            if (!_pendingHostDefaultsApply || room == null || !room.IsHost || room.IsQuickPlay)
            {
                _pendingHostDefaultsApply = false;
                return;
            }

            // The server rejects RoomSettings/RoomRules outside RoomPhase.Lobby; wait for ResultsPacket.
            if (room.Phase != RoomPhase.Lobby)
            {
                return;
            }

            _pendingHostDefaultsApply = false;

            RoomSettings? merged = HostRoomSettingsMemory.MergeForRoom(room.Settings, Config.RoomDefaults);
            if (merged != null)
            {
                UpdateSettings(merged);
                _log.Info("Applied saved host room settings.");
            }
            else if (Config.RoomDefaults == null && !room.Settings.AllowScoreSubmission)
            {
                // Fresh host config against an older server: enable leaderboard upload by default.
                RoomSettings enabledDefaults = room.Settings.Copy();
                enabledDefaults.AllowScoreSubmission = true;
                UpdateSettings(enabledDefaults);
                _log.Info("Enabled leaderboard score submission by default for this room.");
            }

            List<string>? rulesToApply = HostRoomSettingsMemory.BuildRulesToApply(room.ForbiddenModIds, Config.RoomForbiddenMods);
            if (rulesToApply != null)
            {
                var rules = new RoomRulesPacket();
                rules.ForbiddenModIds.AddRange(rulesToApply);
                _connection?.Send(rules);
                _log.Info($"Applied saved host blocked mods ({rulesToApply.Count}).");
            }
        }

        /// <summary>Suggests a level and/or modifiers to the host (replaces the own suggestion).</summary>
        public void Suggest(Suggestion suggestion) => _connection?.Send(new SuggestPacket { Suggestion = suggestion });

        /// <summary>Host only: removes a player from the room.</summary>
        public void Kick(int playerId)
        {
            if (Room?.IsHost == true)
            {
                _connection?.Send(new XC.Protocol.Packets.Lobby.KickPlayerPacket { PlayerId = playerId });
            }
        }

        /// <summary>Host only: bans a player from the room so they cannot rejoin.</summary>
        public void Ban(int playerId)
        {
            if (Room?.IsHost == true)
            {
                _connection?.Send(new BanPlayerPacket { PlayerId = playerId });
            }
        }

        /// <summary>Host only: transfers host rights to another player in the room.</summary>
        public void TransferHost(int playerId)
        {
            if (Room?.IsHost == true)
            {
                _connection?.Send(new TransferHostPacket { PlayerId = playerId });
            }
        }

        /// <summary>
        /// Watches the running round (#3) without taking part: the level runs locally at the
        /// shared position without notes; the server is not involved.
        /// </summary>
        public void Spectate()
        {
            RoomModel? room = Room;
            if (room?.Selection == null || room.Phase != RoomPhase.Playing || Round != null || room.LocalPlayer?.MapAvailability != MapAvailability.Ready)
            {
                return;
            }

            // A late entrant receives the server's live roster immediately after RoomState.
            List<int> participants = room.CurrentParticipants.Where(id => id != room.LocalPlayerId).ToList();
            if (participants.Count == 0)
            {
                return;
            }

            // Spectators run ReplayDelaySec behind the players: the watched player's note
            // events are there before their notes reach the spectator (buffer).
            // Do not add JumpInLoadBufferSec: spectators release immediately on scene load, so
            // shifting startSongTime forward would filter out the first ~1.5 s of notes.
            long delayedStartMs = room.RoundStartTimeServerMs + (long)(Config.ReplayDelaySec * 1000f);
            float nowSec = (ServerTimeMs - delayedStartMs) / 1000f;
            Round = new ActiveRound(room.Selection, participants, allowScoreSubmission: false)
            {
                IsSpectating = true,
                SpectateTargetId = participants[0],
                StartTimeServerMs = delayedStartMs,
                JoinOffsetSec = System.Math.Max(0f, nowSec),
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
        public void JoinRound()
        {
            if (Room is { Phase: RoomPhase.Playing } room && !IsInLevel && Round == null
                && room.LocalPlayer?.MapAvailability == MapAvailability.Ready && !room.ViolatesRules(room.LocalPlayerId))
            {
                _connection?.Send(new JoinRoundPacket());
            }
        }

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

        /// <summary>Host cancels an active lobby start sequence (WaitingForMaps or Countdown).</summary>
        public void CancelStart() => _connection?.Send(new CancelStartPacket());

        /// <summary>Host aborts a loading or running round for everyone and returns all players to the lobby.</summary>
        public void StopRound() => _connection?.Send(new StopRoundPacket());

        public void SendLevelLoaded(bool success)
        {
            _connection?.Send(new LevelLoadedPacket { Success = success });
            if (!success)
            {
                CancelLocalLoad("Could not start the selected level.");
            }
        }

        private void CancelLocalLoad(string reason)
        {
            _log.Warn(reason);
            _loadDeadlineMs = 0;
            Round = null;
            NotifyChanged();
        }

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
            if (result.EndReason == LevelEndReason.Quit)
            {
                Round = null;
            }
        }

        /// <summary>Called by the round launcher around the local level.</summary>
        internal void SetInLevel(bool inLevel)
        {
            IsInLevel = inLevel;
            if (!inLevel)
            {
                ForcedDisconnect = false;
                LevelEnded?.Invoke();
            }

            NotifyChanged();
        }

        protected override void OnModuleEnabled()
        {
            if (_avatars != null)
            {
                _avatars.LocalLookChanged += OnLocalAvatarLookChanged;
            }

            _ = RefreshUserInfoAsync();
        }

        protected override void OnModuleDisabled()
        {
            if (_avatars != null)
            {
                _avatars.LocalLookChanged -= OnLocalAvatarLookChanged;
            }

            Leave();
        }

        private void OnLocalAvatarLookChanged() => _ = SendAvatarLookAsync();

        private void SendPlayerState(bool ready, MapAvailability availability) =>
            _connection?.Send(new SetPlayerStatePacket { IsReady = ready, MapAvailability = availability });

        private void RunServerTask(string what, Func<int, Task> work)
        {
            int attempt = ++_connectAttemptId;
            ClearLastError();
            SetStatus(SessionStatus.Connecting);
            Task.Run(async () =>
            {
                try
                {
                    await work(attempt).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _mainThread.Post(() =>
                    {
                        if (attempt == _connectAttemptId)
                        {
                            _errors?.Report(XcErrorCatalog.FromException(ex, isVoice: false));
                            Fail($"Could not {what}: {ex.Message}");
                        }
                    });
                }
            });
        }

        private void ConnectAndJoinIfCurrent(int attempt, int udpPort, string code, string hostKey)
        {
            if (attempt != _connectAttemptId || !State.IsEnabled)
            {
                return;
            }

            if (!Uri.TryCreate(Config.ServerUrl, UriKind.Absolute, out Uri? serverUri) || string.IsNullOrWhiteSpace(serverUri.Host))
            {
                string msg = $"Invalid server URL: '{Config.ServerUrl}'.";
                _errors?.Report(new XcErrorNotice(XcErrorCode.ServerUnreachable, "Invalid Server Address", msg, "Open XC Settings -> Server to verify protocol, host, and port."));
                Fail(msg);
                return;
            }

            CloseConnection(sendLeave: true);
            Room = null;
            Round = null;
            _roomContext?.SetRoom(null);
            SetStatus(SessionStatus.Connecting);
            _pendingJoin = (code, hostKey);
            _connection = new XcConnection(new SiraNetworkLog(_log));
            _connection.Connected += OnConnected;
            _connection.Disconnected += OnDisconnected;
            _connection.PacketReceived += OnPacket;
            try
            {
                _connection.Connect(serverUri.Host, udpPort, BuildHello());
            }
            catch (Exception ex)
            {
                CloseConnection(sendLeave: false);
                _pendingJoin = null;
                Fail($"Could not connect: {ex.Message}");
            }
        }

        private HelloPacket BuildHello()
        {
            string name = string.IsNullOrEmpty(_userInfo?.UserName) ? FallbackPlayerName : _userInfo!.UserName;
            var hello = new HelloPacket
            {
                ProtocolVersion = ProtocolInfo.ProtocolVersion,
                ModVersion = typeof(MultiplayerSession).Assembly.GetName().Version?.ToString(3) ?? "0.0.0",
                UserId = _userInfo?.UserId ?? string.Empty,
                UserName = Truncate(name, ProtocolInfo.MaxPlayerNameLength),
                Platform = _userInfo?.Platform ?? Platform.Unknown,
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
            _connectAttemptId++;
            _pendingJoin = null;
            _pendingHostDefaultsApply = false;
            CloseConnection(sendLeave: false);
            Room = null;
            Round = null;
            _roomContext?.SetRoom(null);
            (string title, string message, bool forceExitLevel) = DescribeDisconnect(reason);
            ForcedDisconnect = forceExitLevel;
            XcErrorNotice notice = reason != null
                ? XcErrorCatalog.FromServerError(reason.Code, reason.Message)
                : XcErrorCatalog.ConnectionLost();
            _errors?.Report(notice);
            Fail(title, message);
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
            _pendingJoin = null;
            _pendingHostDefaultsApply = false;
            ClearLastError();
            _errors?.ResetCooldowns();
            Room = new RoomModel(state, _connection?.PlayerId ?? 0);
            _roomContext?.SetRoom(state.RoomCode, string.IsNullOrEmpty(state.VoiceToken) ? null : state.VoiceToken, Config.ServerUrl);
            _log.Info($"Joined room {state.RoomCode} with {state.Players.Count} player(s).");
            if (Room.IsHost && !Room.IsQuickPlay)
            {
                _pendingHostDefaultsApply = true;
                TryApplyPendingHostDefaults();
            }

            SetStatus(SessionStatus.InRoom);
        }

        internal void HandleHostChanged(int hostPlayerId)
        {
            if (Room == null)
            {
                return;
            }

            bool wasHost = Room.IsHost;
            Room.HostPlayerId = hostPlayerId;
            if (!Room.IsHost)
            {
                _pendingHostDefaultsApply = false;
            }
            else if (!wasHost && !Room.IsQuickPlay)
            {
                _pendingHostDefaultsApply = true;
                TryApplyPendingHostDefaults();
            }

            NotifyChanged();
        }

        internal void HandleRoomCodeChanged(string roomCode)
        {
            if (Room == null)
            {
                return;
            }

            Room.Code = roomCode;
            _roomContext?.SetRoom(roomCode, string.IsNullOrEmpty(Room.VoiceToken) ? null : Room.VoiceToken, Config.ServerUrl);
            NotifyChanged();
        }

        internal void HandlePlayerLeft(int playerId)
        {
            if (Room == null)
            {
                return;
            }

            Room.Remove(playerId);
            if (Round?.IsSpectating == true)
            {
                List<int> previous = Round.Participants.ToList();
                int oldIndex = previous.IndexOf(playerId);
                List<int> remaining = previous.Where(id => id != playerId).ToList();
                Round.Participants = remaining;
                if (Round.SpectateTargetId == playerId && remaining.Count > 0)
                {
                    int nextIndex = oldIndex >= 0 ? oldIndex % remaining.Count : 0;
                    int nextTarget = remaining[nextIndex];
                    Round.SpectateTargetId = nextTarget;
                    _log.Info($"Spectated player left — auto-switched spectate target to {Room.NameOf(nextTarget)}.");
                }
            }

            NotifyChanged();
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
            _loadDeadlineMs = participating ? load.LoadDeadlineServerMs : 0;
            Room.CurrentParticipants = load.ParticipantIds.ToList();
            if (!joiningRunningRound)
            {
                Room.Phase = RoomPhase.Loading;
                Room.LastResults = null;
                Room.ClearLiveScores();
                Round = participating ? new ActiveRound(load.Selection, load.ParticipantIds.ToList(), load.AllowScoreSubmission) : null;
            }
            else if (participating)
            {
                Round = new ActiveRound(load.Selection, load.ParticipantIds.ToList(), load.AllowScoreSubmission);
                // Start a bit ahead of the current position so loading does not make us late.
                float nowSec = (ServerTimeMs - Room.RoundStartTimeServerMs) / 1000f;
                Round.JoinOffsetSec = System.Math.Max(0f, nowSec + Config.JumpInLoadBufferSec);
                _log.Info($"Joining the running round at {Round.JoinOffsetSec:F1} s.");
            }
            NotifyChanged();
            if (participating && Round != null)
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
                Room.AwaitingRoster = false;
                Room.CurrentParticipants = start.ParticipantIds.ToList();
            }

            if (Round?.IsSpectating == true && Room != null)
            {
                Round.Participants = start.ParticipantIds.Where(id => id != Room.LocalPlayerId).ToList();
                if (!Round.Participants.Contains(Round.SpectateTargetId))
                {
                    Round.SpectateTargetId = Round.Participants.FirstOrDefault();
                }
            }
            else if (Round != null && Room != null && !Round.ResultSent)
            {
                if (!start.ParticipantIds.Contains(Room.LocalPlayerId))
                {
                    if (!Round.StartTimeServerMs.HasValue)
                    {
                        CancelLocalLoad("Not admitted to this round.");
                    }
                    return;
                }
                _loadDeadlineMs = 0;
                Round.Participants = start.ParticipantIds.ToList();
                Round.StartTimeServerMs = start.StartTimeServerMs;
                _log.Info($"Round starts in {start.StartTimeServerMs - ServerTimeMs} ms.");
            }

            NotifyChanged();

            // Auto-enter spectate mode when the player opted in and stayed out of the round.
            if (WantsSpectate && Room != null && Round == null && !IsInLevel
                && Room.Phase == RoomPhase.Playing
                && Room.LocalPlayer?.MapAvailability == MapAvailability.Ready
                && Room.CurrentParticipants.Any(id => id != Room.LocalPlayerId))
            {
                Spectate();
            }
        }

        internal void HandleResults(ResultsPacket results)
        {
            if (Room != null)
            {
                Room.Phase = RoomPhase.Lobby;
                Room.LastResults = results;
                Room.AwaitingRoster = false;
                Room.CurrentParticipants = Array.Empty<int>();
                Room.RoundStartTimeServerMs = 0;
                if (Room.IsQuickPlay)
                {
                    Room.Selection = null;
                }
            }

            Round = null;
            TryApplyPendingHostDefaults();
            NotifyChanged();
            ResultsReceived?.Invoke(results);
        }

        internal void HandleError(ErrorPacket error)
        {
            _log.Warn($"Server error {error.Code}: {error.Message}");
            if (error.Code == ErrorCode.RoundCancelled && Round is { IsSpectating: false, StartTimeServerMs: null })
            {
                CancelLocalLoad(error.Message);
                return;
            }

            (string title, string message, bool forceExitLevel) = DescribeDisconnect(error);
            LastDisconnectTitle = title;
            LastError = message;
            bool isSoftLobbyRejection = error.Code == ErrorCode.MapNotReady
                || error.Code == ErrorCode.RateLimited
                || error.Code == ErrorCode.NotAllReady
                || error.Code == ErrorCode.NoLevelSelected
                || error.Code == ErrorCode.InvalidState
                || error.Code == ErrorCode.NotHost;
            if (!isSoftLobbyRejection)
            {
                _errors?.Report(XcErrorCatalog.FromServerError(error.Code, error.Message));
            }
            if (error.Code == ErrorCode.Kicked || error.Code == ErrorCode.Banned
                || error.Code == ErrorCode.Timeout || error.Code == ErrorCode.RoomNotFound
                || error.Code == ErrorCode.RoomFull || error.Code == ErrorCode.Replaced)
            {
                _connectAttemptId++;
                _pendingJoin = null;
                _pendingHostDefaultsApply = false;
                CloseConnection(sendLeave: false);
                Room = null;
                Round = null;
                ForcedDisconnect = forceExitLevel;
                _roomContext?.SetRoom(null);
                Status = SessionStatus.Offline;
            }

            NotifyChanged();
        }

        internal void NotifyChanged() => Changed?.Invoke();

        private void SetStatus(SessionStatus status)
        {
            Status = status;
            NotifyChanged();
        }

        private void Fail(string message) => Fail("Disconnected", message);

        private void Fail(string title, string message)
        {
            _log.Warn($"{title}: {message}");
            LastDisconnectTitle = title;
            LastError = message;
            Status = SessionStatus.Offline;
            NotifyChanged();
        }

        private static (string Title, string Message, bool ForceExitLevel) DescribeDisconnect(ErrorPacket? reason)
        {
            if (reason == null)
            {
                return ("Disconnected", "Disconnected from the server.", false);
            }

            return reason.Code switch
            {
                ErrorCode.Kicked => ("Kicked by Host", "You were kicked from the lobby by the host.", true),
                ErrorCode.Banned => ("Banned by Host", "You were banned from this lobby by the host.", true),
                ErrorCode.Timeout => ("Connection Timed Out",
                    string.IsNullOrWhiteSpace(reason.Message)
                        ? "Lost connection to the server (20s health check timeout)."
                        : reason.Message,
                    true),
                ErrorCode.Replaced => ("Disconnected", "Another connection signed in with your account.", true),
                ErrorCode.RoomNotFound => ("Room Not Found",
                    string.IsNullOrWhiteSpace(reason.Message) ? "The room no longer exists." : reason.Message,
                    false),
                ErrorCode.RoomFull => ("Room Full",
                    string.IsNullOrWhiteSpace(reason.Message) ? "This room is full." : reason.Message,
                    false),
                _ => ("Disconnected",
                    string.IsNullOrWhiteSpace(reason.Message) ? $"{reason.Code}." : reason.Message,
                    false),
            };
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
                    _mainThread.Post(() => _connection?.Send(new SetAvatarLookPacket { Look = look }));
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
                _userInfo = await _platformUser.GetUserAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not read the platform user: {ex.Message}");
            }
        }

        private static string Truncate(string text, int maxLength) => text.Length <= maxLength ? text : text.Substring(0, maxLength);
    }
}
