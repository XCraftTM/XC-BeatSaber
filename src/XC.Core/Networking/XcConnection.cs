#nullable enable
using System;
using LiteNetLib;
using XC.Core.Time;
using XC.Protocol;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Serialization;
using XC.Protocol.Time;

namespace XC.Core.Networking
{
    /// <summary>
    /// Client side of the XC UDP protocol: connect, handshake, clock sync, send/receive.
    /// </summary>
    /// <remarks>
    /// Game-independent on purpose (no Unity/game types): the same file is compiled
    /// into XC.FakeClient and XC.Server.Tests, so the bots and tests exercise the
    /// exact code the game uses. Not thread-safe: call every method, including
    /// <see cref="Poll"/>, from one thread (Unity main thread in the game).
    /// This is the only place allowed to use XC.LiteNetLib (AGENTS.md §3).
    /// </remarks>
    public sealed class XcConnection : IDisposable
    {
        private const int InitialPingCount = 8;
        private const int InitialPingIntervalMs = 100;
        private const int SteadyPingIntervalMs = 2000;
        private const int DisconnectTimeoutMs = 10_000;

        private readonly IXcNetworkLog _log;
        private readonly PacketSerializer _serializer = new PacketSerializer();
        private readonly EventBasedNetListener _listener = new EventBasedNetListener();
        private readonly NetManager _manager;

        private NetPeer? _peer;
        private HelloPacket? _pendingHello;
        private int _pingsSent;
        private long _nextPingLocalMs;
        private bool _inPoll;
        private bool _disposed;

        /// <summary>Creates an unconnected client.</summary>
        public XcConnection(IXcNetworkLog log)
        {
            _log = log;
            _manager = new NetManager(_listener)
            {
                AutoRecycle = true,
                DisconnectTimeout = DisconnectTimeoutMs,
                ChannelsCount = 1,
            };
            _listener.PeerConnectedEvent += OnPeerConnected;
            _listener.PeerDisconnectedEvent += OnPeerDisconnected;
            _listener.NetworkReceiveEvent += (peer, reader, channel, method) => OnReceive(reader);
        }

        /// <summary>Raised after the server accepted the handshake.</summary>
        public event Action? Connected;

        /// <summary>Raised when the connection closed. The packet is the server's reason, if any.</summary>
        public event Action<ErrorPacket?>? Disconnected;

        /// <summary>Raised for every packet after the handshake (Pong included).</summary>
        public event Action<IXcPacket>? PacketReceived;

        /// <summary>Current state.</summary>
        public ConnectionState State { get; private set; } = ConnectionState.Disconnected;

        /// <summary>Player id assigned by the server (valid when connected).</summary>
        public int PlayerId { get; private set; }

        /// <summary>Server build version from Welcome.</summary>
        public string ServerVersion { get; private set; } = string.Empty;

        /// <summary>Clock offset estimate; see <see cref="ServerTimeMs"/>.</summary>
        public ClockSyncEstimator Clock { get; } = new ClockSyncEstimator();

        /// <summary>Current server time estimate in milliseconds.</summary>
        public long ServerTimeMs => Clock.ToServerTimeMs(LocalClock.NowMs);

        /// <summary>Round-trip time reported by LiteNetLib in milliseconds (0 if not connected).</summary>
        public int PingMs => _peer?.RoundTripTime ?? 0;

        /// <summary>Starts connecting; <paramref name="hello"/> is sent once the UDP link is up.</summary>
        public void Connect(string host, int port, HelloPacket hello)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(XcConnection));
            }

            if (State != ConnectionState.Disconnected)
            {
                throw new InvalidOperationException("Already connected or connecting.");
            }

            if (!_manager.IsRunning && !_manager.Start())
            {
                throw new InvalidOperationException("Could not open a local UDP socket.");
            }

            Clock.Reset();
            _pendingHello = hello;
            State = ConnectionState.Connecting;
            _log.Info($"Connecting to {host}:{port}.");
            try
            {
                _peer = _manager.Connect(host, port, ProtocolInfo.ConnectionKey);
                if (_peer == null)
                {
                    State = ConnectionState.Disconnected;
                    _pendingHello = null;
                    throw new InvalidOperationException($"Could not connect to {host}:{port}.");
                }
            }
            catch
            {
                State = ConnectionState.Disconnected;
                _pendingHello = null;
                throw;
            }
        }

        /// <summary>Sends a packet on its channel. Ignored when not connected.</summary>
        public void Send(IXcPacket packet)
        {
            if (_peer == null || State != ConnectionState.Connected)
            {
                _log.Warn($"Dropped {packet.Id}: not connected.");
                return;
            }

            SendRaw(packet);
        }

        /// <summary>Processes network events and sends clock sync pings. Call every frame.</summary>
        public void Poll()
        {
            if (_disposed)
            {
                return;
            }

            _inPoll = true;
            try
            {
                _manager.PollEvents();
            }
            finally
            {
                _inPoll = false;
            }

            if (State == ConnectionState.Connected && LocalClock.NowMs >= _nextPingLocalMs)
            {
                SendPing();
            }
        }

        /// <summary>Closes the connection.</summary>
        public void Disconnect()
        {
            _peer?.Disconnect();
            if (!_inPoll)
            {
                _manager.PollEvents();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _manager.Stop();
            _peer = null;
            _pendingHello = null;
            State = ConnectionState.Disconnected;
        }

        private void SendRaw(IXcPacket packet) =>
            _peer?.Send(_serializer.Encode(packet), ToDeliveryMethod(packet.Channel));

        private void OnPeerConnected(NetPeer peer)
        {
            if (State != ConnectionState.Connecting || (_peer != null && peer != _peer))
            {
                return;
            }

            _peer = peer;
            State = ConnectionState.Handshaking;
            if (_pendingHello != null)
            {
                SendRaw(_pendingHello);
            }
        }

        private void OnPeerDisconnected(NetPeer peer, DisconnectInfo info)
        {
            if (_peer != null && peer != _peer)
            {
                return;
            }

            ErrorPacket? reason = TryReadDisconnectReason(info);
            State = ConnectionState.Disconnected;
            _peer = null;
            _pendingHello = null;
            PlayerId = 0;
            ServerVersion = string.Empty;
            _log.Info($"Disconnected ({info.Reason}{(reason != null ? ": " + reason.Code + " - " + reason.Message : string.Empty)}).");
            InvokeSafe(() => Disconnected?.Invoke(reason), nameof(Disconnected));
        }

        private void OnReceive(NetPacketReader reader)
        {
            IXcPacket packet;
            try
            {
                packet = _serializer.Decode(reader.RawData, reader.UserDataOffset, reader.UserDataSize);
            }
            catch (XcProtocolException ex)
            {
                _log.Warn($"Dropped invalid packet from server: {ex.Message}");
                return;
            }

            if (packet is WelcomePacket welcome)
            {
                if (State == ConnectionState.Handshaking)
                {
                    HandleWelcome(welcome);
                }
                else
                {
                    _log.Warn("Ignored unexpected Welcome packet.");
                }

                return;
            }

            if (State != ConnectionState.Connected)
            {
                _log.Warn($"Dropped {packet.Id} before handshake finished.");
                return;
            }

            if (packet is PongPacket pong)
            {
                Clock.AddSample(pong.ClientTimeMs, pong.ServerTimeMs, LocalClock.NowMs);
            }

            InvokeSafe(() => PacketReceived?.Invoke(packet), nameof(PacketReceived));
        }

        private void HandleWelcome(WelcomePacket welcome)
        {
            PlayerId = welcome.PlayerId;
            ServerVersion = welcome.ServerVersion;
            _pendingHello = null;
            State = ConnectionState.Connected;
            _pingsSent = 0;
            _nextPingLocalMs = LocalClock.NowMs;
            _log.Info($"Connected as player {PlayerId} (server {ServerVersion}).");
            InvokeSafe(() => Connected?.Invoke(), nameof(Connected));
        }

        private void InvokeSafe(Action action, string eventName)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                _log.Warn($"Handler for {eventName} threw: {ex.Message}");
            }
        }

        private void SendPing()
        {
            Send(new PingPacket { ClientTimeMs = LocalClock.NowMs });
            _pingsSent++;

            // A quick burst gives a usable estimate within ~1 s, then we keep it fresh slowly.
            int intervalMs = _pingsSent < InitialPingCount ? InitialPingIntervalMs : SteadyPingIntervalMs;
            _nextPingLocalMs = LocalClock.NowMs + intervalMs;
        }

        private ErrorPacket? TryReadDisconnectReason(DisconnectInfo info)
        {
            if (info.AdditionalData == null || info.AdditionalData.AvailableBytes == 0)
            {
                return null;
            }

            try
            {
                NetPacketReader data = info.AdditionalData;
                return _serializer.Decode(data.RawData, data.Position, data.AvailableBytes) as ErrorPacket;
            }
            catch (XcProtocolException)
            {
                return null;
            }
        }

        private static DeliveryMethod ToDeliveryMethod(DeliveryChannel channel) => channel switch
        {
            DeliveryChannel.ReliableOrdered => DeliveryMethod.ReliableOrdered,
            DeliveryChannel.ReliableUnordered => DeliveryMethod.ReliableUnordered,
            DeliveryChannel.Sequenced => DeliveryMethod.Sequenced,
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };
    }
}
