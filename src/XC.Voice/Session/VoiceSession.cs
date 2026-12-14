#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SiraUtil.Logging;
using UnityEngine;
using XC.Core.Api;
using XC.Core.Config;
using XC.Core.Errors;
using XC.Core.Networking;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Packets.Voice;
using XC.Voice.Audio;
using XC.Voice.Config;
using Zenject;

namespace XC.Voice.Session
{
    /// <summary>
    /// App-wide voice chat controller surviving all scene transitions (menu ↔ solo ↔ multiplayer).
    /// Automatically connects on game startup when configured in LobbyCode / AutoSwitch mode,
    /// or follows the active multiplayer room via <see cref="IXcRoomContext"/>.
    /// Main-thread only.
    /// </summary>
    internal sealed class VoiceSession : XcModuleBehaviour<VoiceModule>, ITickable, IXcVoiceControl
    {
        private const string FallbackPlayerName = "Player";
        private const float InitialReconnectDelaySec = 2f;
        private const float MaxReconnectDelaySec = 15f;

        private readonly Dictionary<string, float> _unmutedUserVolumes = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        private readonly SiraLog _log;
        private readonly JsonConfigStore _configStore;
        private readonly VoiceServerApi _api;
        private readonly IXcRoomContext? _roomContext;
        private readonly IXcPlatformUserProvider? _platformUser;
        private readonly IXcServerSettings? _serverSettings;
        private readonly IXcErrorNotifier? _errors;
        private readonly VoiceMainThreadQueue _mainThread = new VoiceMainThreadQueue();
        private readonly MicrophoneCapture _mic = new MicrophoneCapture();
        private readonly VoiceSpeakerBank _speakers = new VoiceSpeakerBank();
        private readonly Dictionary<int, VoicePeerState> _peers = new Dictionary<int, VoicePeerState>();
        private readonly List<VoicePeerState> _peerSnapshot = new List<VoicePeerState>();

        private OpusCodec? _encoder;

        private XcConnection? _connection;
        private string? _connectedServerUrl;
        private string? _joinedChannelHex;
        private string? _pendingChannelHex;
        private string? _desiredServerUrl;
        private byte[]? _desiredChannelKey;
        private string? _desiredChannelHex;
        private string _desiredChannelLabel = string.Empty;

        private string _userId = string.Empty;
        private string _displayName = FallbackPlayerName;
        private Platform _platform = Platform.Unknown;
        private int _connectAttemptId;
        private ushort _audioSequence;
        private float _nextReconnectAt = -1f;
        private float _reconnectDelaySec = InitialReconnectDelaySec;

        public VoiceSession(
            IXcModuleState<VoiceModule> state,
            SiraLog log,
            JsonConfigStore configStore,
            VoiceServerApi api,
            [InjectOptional] IXcRoomContext? roomContext,
            [InjectOptional] IXcPlatformUserProvider? platformUser,
            [InjectOptional] IXcServerSettings? serverSettings,
            [InjectOptional] IXcErrorNotifier? errors)
            : base(state)
        {
            _log = log;
            _configStore = configStore;
            _api = api;
            _roomContext = roomContext;
            _platformUser = platformUser;
            _serverSettings = serverSettings;
            _errors = errors;

            Config = configStore.Load<VoiceConfig>(VoiceConfig.FileName);
            ClampConfig(Config);
            if (_serverSettings != null)
            {
                if (_serverSettings.SyncVoiceServer)
                {
                    Config.ServerUrl = _serverSettings.ServerUrl;
                }

                _serverSettings.ServerUrlChanged += OnSharedServerUrlChanged;
                _serverSettings.SyncVoiceServerChanged += OnSharedSyncChanged;
            }

            configStore.Save(VoiceConfig.FileName, Config);
            IsMuted = Config.StartMuted;
        }

        /// <summary>True when Voice automatically mirrors the shared Multiplayer server URL.</summary>
        public bool IsSyncedWithMultiplayer => _serverSettings?.SyncVoiceServer ?? true;

        /// <summary>Enables or disables syncing Voice's server URL with XC Multiplayer.</summary>
        public void SetSyncWithMultiplayer(bool sync)
        {
            _serverSettings?.SetSyncVoiceServer(sync);
            if (sync && _serverSettings != null && !string.Equals(Config.ServerUrl, _serverSettings.ServerUrl, StringComparison.Ordinal))
            {
                Config.ServerUrl = _serverSettings.ServerUrl;
                ApplyConfig();
            }
            else
            {
                NotifyChanged();
            }
        }

        /// <summary>Updates the Voice server URL (also updating shared Multiplayer server URL when sync is enabled).</summary>
        public void SetServerUrl(string url)
        {
            string normalized = (url ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(normalized))
            {
                normalized = CoreConfig.DefaultServerUrl;
            }

            Config.ServerUrl = normalized;
            if (_serverSettings != null && _serverSettings.SyncVoiceServer)
            {
                _serverSettings.SetServerUrl(normalized);
            }

            ApplyConfig();
        }

        private void OnSharedServerUrlChanged(string newUrl)
        {
            if (_serverSettings == null || !_serverSettings.SyncVoiceServer)
            {
                return;
            }

            if (string.Equals(Config.ServerUrl, newUrl, StringComparison.Ordinal))
            {
                return;
            }

            Config.ServerUrl = newUrl;
            ApplyConfig();
        }

        private void OnSharedSyncChanged(bool sync)
        {
            if (sync && _serverSettings != null && !string.Equals(Config.ServerUrl, _serverSettings.ServerUrl, StringComparison.Ordinal))
            {
                Config.ServerUrl = _serverSettings.ServerUrl;
                ApplyConfig();
            }
            else
            {
                NotifyChanged();
            }
        }

        /// <summary>Raised whenever connection state, mute state, or peer list changes.</summary>
        public event Action? Changed;

        public VoiceConfig Config { get; }

        public VoiceConnectionStatus Status { get; private set; } = VoiceConnectionStatus.Disabled;

        public string? LastError { get; private set; }

        public string ActiveChannelLabel => _desiredChannelLabel;

        public bool IsMuted { get; private set; }

        bool IXcVoiceControl.IsAvailable => State.IsEnabled;

        bool IXcVoiceControl.IsConnected => Status == VoiceConnectionStatus.Connected;

        public float GetUserVolume(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return 1f;
            }

            return Config.PerUserVolume.TryGetValue(displayName, out float custom)
                ? Clamp(custom, 0f, 2f)
                : 1f;
        }

        public void SetUserVolume(string displayName, float volume)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return;
            }

            float clamped = Clamp(volume, 0f, 2f);
            if (clamped > 0.001f)
            {
                _unmutedUserVolumes[displayName] = clamped;
            }

            if (Math.Abs(clamped - 1f) < 0.001f)
            {
                Config.PerUserVolume.Remove(displayName);
            }
            else
            {
                Config.PerUserVolume[displayName] = clamped;
            }

            _configStore.Save(VoiceConfig.FileName, Config);
            UpdateSpeakerGains();
            NotifyChanged();
        }

        public bool IsUserMuted(string displayName) => GetUserVolume(displayName) <= 0.001f;

        public void SetUserMuted(string displayName, bool muted)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return;
            }

            if (muted)
            {
                float current = GetUserVolume(displayName);
                if (current > 0.001f)
                {
                    _unmutedUserVolumes[displayName] = current;
                }

                SetUserVolume(displayName, 0f);
            }
            else
            {
                float restore = _unmutedUserVolumes.TryGetValue(displayName, out float prev) && prev > 0.001f ? prev : 1f;
                SetUserVolume(displayName, restore);
            }
        }

        public bool IsPushToTalkHeld { get; private set; }

        /// <summary>True while Voice Settings are open so the HUD icon previews live while adjusting offsets.</summary>
        public bool IsHudPreviewActive { get; set; }

        /// <summary>True when outgoing microphone audio is currently blocked (muted or Push-to-Talk not held).</summary>
        public bool IsEffectivelyMuted =>
            IsMuted || (Config.ActivationMode == VoiceActivationMode.Hold && !IsPushToTalkHeld);

        public bool IsLocalSpeaking =>
            !IsEffectivelyMuted && (_mic.IsSpeaking || (Config.ActivationMode == VoiceActivationMode.Hold && IsPushToTalkHeld));

        public bool IsMicrophoneActive => _mic.IsCapturing;

        public int LocalPeerId => _connection?.PlayerId ?? 0;

        public int PingMs => _connection?.PingMs ?? 0;

        public IReadOnlyList<VoicePeerState> Peers => _peerSnapshot;

        /// <summary>Returns true if the given peer recently sent audio (or is the local speaker).</summary>
        public bool IsPeerSpeaking(int peerId) =>
            peerId == LocalPeerId ? IsLocalSpeaking : _speakers.IsPeerSpeaking(peerId);

        /// <summary>Persists settings and immediately applies mode, code, server, device, or volume changes.</summary>
        public void ApplyConfig(bool restartMicrophone = false)
        {
            ClampConfig(Config);
            _configStore.Save(VoiceConfig.FileName, Config);
            UpdateSpeakerGains();

            if (Config.ActivationMode != VoiceActivationMode.Hold && IsPushToTalkHeld)
            {
                IsPushToTalkHeld = false;
            }

            if (!State.IsEnabled)
            {
                NotifyChanged();
                return;
            }

            if (restartMicrophone && Status == VoiceConnectionStatus.Connected)
            {
                EnsureMicrophoneRunning();
            }

            ReconcileTarget();
            NotifyChanged();
        }

        /// <summary>Updates Push-to-Talk held state (driven by <see cref="Input.VoiceInputController"/>).</summary>
        public void SetPushToTalkHeld(bool held)
        {
            if (IsPushToTalkHeld == held)
            {
                return;
            }

            IsPushToTalkHeld = held;
            NotifyChanged();
        }

        /// <summary>Toggles local microphone mute and informs peers in the current channel.</summary>
        public void ToggleMute() => SetMuted(!IsMuted);

        /// <summary>Sets local microphone mute state.</summary>
        public void SetMuted(bool muted)
        {
            if (IsMuted == muted)
            {
                return;
            }

            IsMuted = muted;
            if (_connection?.State == ConnectionState.Connected && _joinedChannelHex != null)
            {
                _connection.Send(new VoiceMuteStatePacket { IsMuted = muted });
            }

            if (_peers.TryGetValue(LocalPeerId, out VoicePeerState? self))
            {
                self.IsMuted = muted;
            }

            NotifyChanged();
        }

        public void Tick()
        {
            _mainThread.Drain(ex => _log.Warn($"Voice main-thread action failed: {ex.Message}"));

            if (!State.IsEnabled)
            {
                return;
            }

            _connection?.Poll();

            if (_nextReconnectAt >= 0f && Time.unscaledTime >= _nextReconnectAt)
            {
                _nextReconnectAt = -1f;
                ReconcileTarget();
            }

            if (Status == VoiceConnectionStatus.Connected && _connection?.State == ConnectionState.Connected && _joinedChannelHex != null)
            {
                float vad = (Config.ActivationMode == VoiceActivationMode.Hold && IsPushToTalkHeld && !IsMuted)
                    ? 0f
                    : Config.VadThreshold;
                _mic.ReadFrames(OnCapturedVoiceFrame, Config.MicGain, vad, IsEffectivelyMuted, Config.VoiceCleanup, _speakers.LoudestReference());
            }
        }

        protected override void OnModuleEnabled()
        {
            _encoder ??= new OpusCodec();
            IsMuted = Config.StartMuted;
            IsPushToTalkHeld = false;
            Status = VoiceConnectionStatus.Idle;
            LastError = null;
            _nextReconnectAt = -1f;
            _reconnectDelaySec = InitialReconnectDelaySec;

            if (_roomContext != null)
            {
                _roomContext.RoomChanged += OnRoomContextChanged;
            }

            _ = LoadPlatformUserAndConnectAsync();
        }

        protected override void OnModuleDisabled()
        {
            if (_roomContext != null)
            {
                _roomContext.RoomChanged -= OnRoomContextChanged;
            }

            _connectAttemptId++;
            _nextReconnectAt = -1f;
            _desiredServerUrl = null;
            _desiredChannelKey = null;
            _desiredChannelHex = null;
            _desiredChannelLabel = string.Empty;
            IsPushToTalkHeld = false;

            _mic.StopCapture();
            _speakers.Clear();
            ClearPeers();
            CloseConnection(sendLeave: true);
            _encoder?.Dispose();
            _encoder = null;
            Status = VoiceConnectionStatus.Disabled;
            LastError = null;
            NotifyChanged();
        }

        private async Task LoadPlatformUserAndConnectAsync()
        {
            if (_platformUser != null)
            {
                try
                {
                    XcPlatformUser? info = await _platformUser.GetUserAsync(CancellationToken.None).ConfigureAwait(false);
                    if (info != null)
                    {
                        _mainThread.Post(() =>
                        {
                            _userId = info.UserId;
                            _displayName = string.IsNullOrWhiteSpace(info.DisplayName)
                                ? FallbackPlayerName
                                : Truncate(info.DisplayName.Trim(), ProtocolInfo.MaxPlayerNameLength);
                            _platform = info.Platform;
                        });
                    }
                }
                catch (Exception ex)
                {
                    _log.Warn($"Could not read Beat Saber user profile for voice chat: {ex.Message}");
                }
            }

            _mainThread.Post(() =>
            {
                if (State.IsEnabled)
                {
                    ReconcileTarget();
                }
            });
        }

        private void OnRoomContextChanged()
        {
            _mainThread.Post(() =>
            {
                if (State.IsEnabled)
                {
                    ReconcileTarget();
                }
            });
        }

        public void Reconnect()
        {
            if (!State.IsEnabled) return;
            _reconnectDelaySec = InitialReconnectDelaySec;
            CloseConnection(sendLeave: true);
            ReconcileTarget();
        }

        private void ReconcileTarget()
        {
            ResolveDesiredTarget(out string? serverUrl, out byte[]? key, out string label);
            string? hex = key == null ? null : VoiceChannelKey.ToHex(key);

            _desiredServerUrl = serverUrl;
            _desiredChannelKey = key;
            _desiredChannelHex = hex;
            _desiredChannelLabel = label;

            if (serverUrl == null || string.IsNullOrWhiteSpace(serverUrl) || key == null || hex == null)
            {
                _connectAttemptId++;
                _nextReconnectAt = -1f;
                _mic.StopCapture();
                _speakers.Clear();
                ClearPeers();
                CloseConnection(sendLeave: true);
                LastError = null;
                Status = VoiceConnectionStatus.Idle;
                NotifyChanged();
                return;
            }

            // Reuse existing ENet connection if already connected to the same server.
            if (_connection != null && _connection.State == ConnectionState.Connected
                && string.Equals(_connectedServerUrl, serverUrl, StringComparison.OrdinalIgnoreCase))
            {
                if (_pendingChannelHex == null && !string.Equals(_joinedChannelHex, hex, StringComparison.Ordinal))
                {
                    SendJoinChannel(key);
                }

                return;
            }

            // Already connecting to the same server: OnConnected will send the latest _desiredChannelKey.
            if (_connection != null && _connection.State == ConnectionState.Connecting
                && string.Equals(_connectedServerUrl, serverUrl, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            StartConnect(serverUrl);
        }

        private void ResolveDesiredTarget(out string? serverUrl, out byte[]? channelKey, out string label)
        {
            bool hasRoom = _roomContext != null && !string.IsNullOrWhiteSpace(_roomContext.ActiveVoiceToken);
            bool hasLobbyCode = VoiceChannelKey.TryFromLobbyCode(Config.ChannelCode, out byte[] lobbyKey);
            string defaultUrl = Config.ServerUrl.Trim();

            switch (Config.Mode)
            {
                case VoiceMode.MultiplayerOnly:
                    if (hasRoom)
                    {
                        serverUrl = string.IsNullOrWhiteSpace(_roomContext!.ActiveServerUrl) ? defaultUrl : _roomContext.ActiveServerUrl!.Trim();
                        channelKey = VoiceChannelKey.FromRoomToken(_roomContext.ActiveVoiceToken!);
                        label = "Multiplayer";
                        return;
                    }

                    break;

                case VoiceMode.AutoSwitch:
                    if (hasRoom)
                    {
                        serverUrl = string.IsNullOrWhiteSpace(_roomContext!.ActiveServerUrl) ? defaultUrl : _roomContext.ActiveServerUrl!.Trim();
                        channelKey = VoiceChannelKey.FromRoomToken(_roomContext.ActiveVoiceToken!);
                        label = "Multiplayer";
                        return;
                    }

                    if (hasLobbyCode)
                    {
                        serverUrl = defaultUrl;
                        channelKey = lobbyKey;
                        label = "Lobby";
                        return;
                    }

                    break;

                case VoiceMode.LobbyCode:
                default:
                    if (hasLobbyCode)
                    {
                        serverUrl = defaultUrl;
                        channelKey = lobbyKey;
                        label = "Lobby";
                        return;
                    }

                    break;
            }

            serverUrl = null;
            channelKey = null;
            label = string.Empty;
        }

        private void StartConnect(string serverUrl)
        {
            int attempt = ++_connectAttemptId;
            _nextReconnectAt = -1f;
            _mic.StopCapture();
            _speakers.Clear();
            ClearPeers();
            CloseConnection(sendLeave: true);

            if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out Uri? uri) || string.IsNullOrWhiteSpace(uri.Host))
            {
                FailAndScheduleReconnect($"Invalid server URL: '{serverUrl}'.", scheduleReconnect: false);
                return;
            }

            _connectedServerUrl = serverUrl;
            LastError = null;
            Status = VoiceConnectionStatus.Connecting;
            NotifyChanged();

            Task.Run(async () =>
            {
                try
                {
                    (int protocol, int udpPort) = await _api.GetStatusAsync(serverUrl).ConfigureAwait(false);
                    if (protocol != ProtocolInfo.ProtocolVersion)
                    {
                        throw new InvalidOperationException($"Server protocol {protocol} != {ProtocolInfo.ProtocolVersion}.");
                    }

                    _mainThread.Post(() => FinishConnectIfCurrent(attempt, uri.Host, udpPort, serverUrl));
                }
                catch (Exception ex)
                {
                    _mainThread.Post(() =>
                    {
                        if (attempt == _connectAttemptId && State.IsEnabled)
                        {
                            _errors?.Report(XcErrorCatalog.FromException(ex, isVoice: true));
                            FailAndScheduleReconnect($"Voice server unreachable: {ex.Message}", scheduleReconnect: true);
                        }
                    });
                }
            });
        }

        private void FinishConnectIfCurrent(int attempt, string host, int udpPort, string serverUrl)
        {
            if (attempt != _connectAttemptId || !State.IsEnabled || _desiredChannelKey == null)
            {
                return;
            }

            _connectedServerUrl = serverUrl;
            _connection = new XcConnection(new VoiceNetworkLog(_log));
            _connection.Connected += OnConnected;
            _connection.Disconnected += OnDisconnected;
            _connection.PacketReceived += OnPacket;

            try
            {
                _connection.Connect(host, udpPort, BuildHello());
            }
            catch (Exception ex)
            {
                CloseConnection(sendLeave: false);
                FailAndScheduleReconnect($"Voice connect failed: {ex.Message}", scheduleReconnect: true);
            }
        }

        private HelloPacket BuildHello()
        {
            var hello = new HelloPacket
            {
                ProtocolVersion = ProtocolInfo.ProtocolVersion,
                ModVersion = typeof(VoiceSession).Assembly.GetName().Version?.ToString(3) ?? "0.1.0",
                UserId = _userId,
                UserName = _displayName,
                Platform = _platform,
            };
            hello.Capabilities.Add("XC.Voice");
            return hello;
        }

        private void OnConnected()
        {
            if (_desiredChannelKey != null)
            {
                SendJoinChannel(_desiredChannelKey);
            }
        }

        private void SendJoinChannel(byte[] channelKey)
        {
            if (_connection == null || _connection.State != ConnectionState.Connected)
            {
                return;
            }

            // ChannelState has no request id. Serialize switches and ignore audio until acknowledged.
            _pendingChannelHex = VoiceChannelKey.ToHex(channelKey);
            _joinedChannelHex = null;
            _mic.StopCapture();
            _speakers.Clear();
            ClearPeers();
            _connection.Send(new JoinVoiceChannelPacket
            {
                ChannelKey = channelKey,
                DisplayName = _displayName,
                IsMuted = IsMuted,
            });
            Status = VoiceConnectionStatus.Connecting;
            NotifyChanged();
        }

        private void OnDisconnected(ErrorPacket? reason)
        {
            _mic.StopCapture();
            _speakers.Clear();
            ClearPeers();
            CloseConnection(sendLeave: false);

            bool shouldRetry = reason == null || (reason.Code != ErrorCode.IncompatibleProtocol && reason.Code != ErrorCode.Replaced);
            string message = reason == null ? "Voice connection lost." : $"Voice disconnected: {reason.Message}";
            XcErrorNotice notice = reason != null
                ? XcErrorCatalog.FromServerError(reason.Code, reason.Message)
                : XcErrorCatalog.ConnectionLost(message, isVoice: true);
            _errors?.Report(notice);
            FailAndScheduleReconnect(message, scheduleReconnect: shouldRetry && _desiredChannelKey != null);
        }

        private void OnPacket(IXcPacket packet)
        {
            switch (packet)
            {
                case VoiceChannelStatePacket state:
                    HandleChannelState(state);
                    break;
                case VoicePeerJoinedPacket joined:
                    HandlePeerJoined(joined.Peer);
                    break;
                case VoicePeerLeftPacket left:
                    HandlePeerLeft(left.PeerId);
                    break;
                case VoiceMuteStatePacket mute:
                    HandlePeerMute(mute);
                    break;
                case VoiceAudioPacket audio:
                    HandleVoiceAudio(audio);
                    break;
                case ErrorPacket error:
                    _log.Warn($"Voice server error {error.Code}: {error.Message}");
                    LastError = error.Message;
                    _errors?.Report(XcErrorCatalog.FromServerError(error.Code, error.Message));
                    if (_pendingChannelHex != null && error.Code == ErrorCode.RoomFull)
                    {
                        _pendingChannelHex = null;
                        _connection?.Send(new LeaveVoiceChannelPacket());
                        _speakers.Clear();
                        ClearPeers();
                        FailAndScheduleReconnect("Voice channel full. Retrying…", scheduleReconnect: true);
                        return;
                    }

                    NotifyChanged();
                    break;
            }
        }

        private void HandleChannelState(VoiceChannelStatePacket state)
        {
            if (_pendingChannelHex == null)
            {
                return;
            }

            _joinedChannelHex = _pendingChannelHex;
            _pendingChannelHex = null;
            if (_joinedChannelHex != _desiredChannelHex)
            {
                ReconcileTarget();
                return;
            }

            _nextReconnectAt = -1f;
            _reconnectDelaySec = InitialReconnectDelaySec;
            _speakers.Clear();
            _peers.Clear();
            for (int i = 0; i < state.Peers.Count; i++)
            {
                VoicePeer peer = state.Peers[i];
                _peers[peer.PeerId] = new VoicePeerState(peer.PeerId, peer.DisplayName, peer.IsMuted);
            }

            if (_peers.TryGetValue(LocalPeerId, out var local) && local.IsMuted != IsMuted)
            {
                local.IsMuted = IsMuted;
                _connection?.Send(new VoiceMuteStatePacket { IsMuted = IsMuted });
            }

            RebuildPeerSnapshot();
            LastError = null;
            Status = VoiceConnectionStatus.Connected;
            EnsureMicrophoneRunning();
            _log.Info($"Voice chat connected ({_desiredChannelLabel}, {_peers.Count} user(s)).");
            NotifyChanged();
        }

        private void HandlePeerJoined(VoicePeer peer)
        {
            _peers[peer.PeerId] = new VoicePeerState(peer.PeerId, peer.DisplayName, peer.IsMuted);
            RebuildPeerSnapshot();
            NotifyChanged();
        }

        private void HandlePeerLeft(int peerId)
        {
            _peers.Remove(peerId);
            _speakers.RemovePeer(peerId);
            RebuildPeerSnapshot();
            NotifyChanged();
        }

        private void HandlePeerMute(VoiceMuteStatePacket mute)
        {
            if (_peers.TryGetValue(mute.PeerId, out VoicePeerState? peer))
            {
                peer.IsMuted = mute.IsMuted;
                NotifyChanged();
            }
        }

        private void HandleVoiceAudio(VoiceAudioPacket audio)
        {
            if (_joinedChannelHex == null || !_peers.ContainsKey(audio.SenderId) || audio.SenderId == LocalPeerId || audio.OpusFrame.Length == 0)
            {
                return;
            }

            _speakers.PushAudio(audio.SenderId, audio.Sequence, audio.OpusFrame, ComputeGainForPeer(audio.SenderId));
        }

        private void OnCapturedVoiceFrame(float[] pcmFrame)
        {
            if (_connection == null || _connection.State != ConnectionState.Connected || _joinedChannelHex == null || _encoder == null)
            {
                return;
            }

            byte[] encoded;
            try
            {
                encoded = _encoder.Encode(pcmFrame);
            }
            catch (Exception ex)
            {
                _log.Warn($"Opus encode failed: {ex.Message}");
                return;
            }

            if (encoded.Length == 0 || encoded.Length > VoiceAudioPacket.MaxOpusFrameBytes)
            {
                return;
            }

            _connection.Send(new VoiceAudioPacket
            {
                Sequence = unchecked(++_audioSequence),
                OpusFrame = encoded,
            });
        }

        private void EnsureMicrophoneRunning()
        {
            if (!_mic.StartCapture(Config.InputDevice))
            {
                _log.Warn($"Microphone capture unavailable ({_mic.LastError ?? "unknown"}); listening only.");
            }
        }

        private float ComputeGainForPeer(int peerId)
        {
            float userMul = 1f;
            if (_peers.TryGetValue(peerId, out VoicePeerState? peer)
                && Config.PerUserVolume.TryGetValue(peer.DisplayName, out float custom))
            {
                userMul = Math.Max(0f, Math.Min(2f, custom));
            }

            return Math.Max(0f, Math.Min(2f, Config.MasterVolume * userMul));
        }

        private void UpdateSpeakerGains() => _speakers.UpdateAllGains(ComputeGainForPeer);

        private void CloseConnection(bool sendLeave)
        {
            XcConnection? connection = _connection;
            _connection = null;
            _connectedServerUrl = null;
            _pendingChannelHex = null;
            _joinedChannelHex = null;
            if (connection == null)
            {
                return;
            }

            connection.Connected -= OnConnected;
            connection.Disconnected -= OnDisconnected;
            connection.PacketReceived -= OnPacket;
            if (sendLeave && connection.State == ConnectionState.Connected)
            {
                connection.Send(new LeaveVoiceChannelPacket());
                connection.Disconnect();
            }

            connection.Dispose();
        }

        private void FailAndScheduleReconnect(string message, bool scheduleReconnect)
        {
            _log.Warn(message);
            LastError = message;
            Status = VoiceConnectionStatus.Error;

            if (scheduleReconnect && State.IsEnabled)
            {
                _nextReconnectAt = Time.unscaledTime + _reconnectDelaySec;
                _reconnectDelaySec = Math.Min(MaxReconnectDelaySec, _reconnectDelaySec * 2f);
            }

            NotifyChanged();
        }

        private void ClearPeers()
        {
            _peers.Clear();
            _peerSnapshot.Clear();
        }

        private void RebuildPeerSnapshot()
        {
            _peerSnapshot.Clear();
            _peerSnapshot.AddRange(_peers.Values);
            _peerSnapshot.Sort((a, b) => a.PeerId.CompareTo(b.PeerId));
        }

        private void NotifyChanged() => Changed?.Invoke();

        private static void ClampConfig(VoiceConfig config)
        {
            config.ChannelCode = (config.ChannelCode ?? string.Empty).Trim();
            if (config.ChannelCode.Length > VoiceChannelKey.MaxCodeLength)
            {
                config.ChannelCode = config.ChannelCode.Substring(0, VoiceChannelKey.MaxCodeLength);
            }

            config.ServerUrl = string.IsNullOrWhiteSpace(config.ServerUrl) ? XC.Core.Config.CoreConfig.DefaultServerUrl : config.ServerUrl.Trim();
            config.InputDevice = config.InputDevice ?? string.Empty;
            config.MasterVolume = Clamp(config.MasterVolume, VoiceConfig.MinMasterVolume, VoiceConfig.MaxMasterVolume);
            config.MicGain = Clamp(config.MicGain, VoiceConfig.MinMicGain, VoiceConfig.MaxMicGain);
            config.VadThreshold = Clamp(config.VadThreshold, VoiceConfig.MinVadThreshold, VoiceConfig.MaxVadThreshold);
            config.HudOpacity = Clamp(config.HudOpacity, 0f, 1f);
            config.HudOffsetCamX = Clamp(config.HudOffsetCamX, 0f, 1f);
            config.HudOffsetCamY = Clamp(config.HudOffsetCamY, 0f, 1f);
            config.HudOffsetCamZ = Clamp(config.HudOffsetCamZ, 0.30f, 1.20f);
            config.PerUserVolume ??= new Dictionary<string, float>();
        }

        private static float Clamp(float value, float min, float max) =>
            float.IsNaN(value) || float.IsInfinity(value) ? min : Math.Max(min, Math.Min(max, value));

        private static string Truncate(string text, int maxLength) => text.Length <= maxLength ? text : text.Substring(0, maxLength);
    }
}
