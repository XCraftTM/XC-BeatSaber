#nullable enable
using System;
using ENet;
using XC.Core.Time;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Serialization;
using XC.Protocol.Time;

namespace XC.Core.Networking
{
    /// <summary>
    /// Client side of the XC UDP protocol over ENet: connect, handshake, clock sync, send/receive.
    /// </summary>
    /// <remarks>
    /// Game-independent on purpose (no Unity/game types): the same file is compiled
    /// into XC.FakeClient and XC.Server.Tests, so the bots and tests exercise the
    /// exact code the game uses. Not thread-safe: call every method, including
    /// <see cref="Poll"/>, from one thread (Unity main thread in the game).
    /// This is the only client place allowed to use ENet (AGENTS.md §3).
    /// </remarks>
    public sealed class XcConnection : IDisposable
    {
        /// <summary>Maximum time without any packet or pong from the server before disconnecting.</summary>
        public const long HealthCheckTimeoutMs = 20_000;

        private const int InitialPingCount = 8;
        private const int InitialPingIntervalMs = 100;
        private const int SteadyPingIntervalMs = 2000;
        private const uint DisconnectTimeoutLimit = 32;
        private const uint DisconnectTimeoutMinMs = 3_000;
        private const uint DisconnectTimeoutMaxMs = 10_000;

        private readonly IXcNetworkLog _log;
        private readonly Func<long> _nowMs;
        private readonly PacketSerializer _serializer = new PacketSerializer();
        private readonly byte[] _receiveBuffer = new byte[ProtocolInfo.MaxPacketSizeBytes];

        private Host? _host;
        private Peer _peer;
        private bool _hasPeer;
        private HelloPacket? _pendingHello;
        private ErrorPacket? _pendingFatalError;
        private int _pingsSent;
        private long _nextPingLocalMs;
        private long _lastActivityOrPongLocalMs;
        private bool _disconnecting;
        private bool _disposed;

        /// <summary>Creates an unconnected client.</summary>
        public XcConnection(IXcNetworkLog log) : this(log, () => LocalClock.NowMs)
        {
        }

        internal XcConnection(IXcNetworkLog log, Func<long> nowMs)
        {
            _log = log;
            _nowMs = nowMs;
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
        public long ServerTimeMs => Clock.ToServerTimeMs(_nowMs());

        /// <summary>Round-trip time reported by ENet in milliseconds (0 if not connected).</summary>
        public int PingMs => _hasPeer && _peer.IsSet ? (int)_peer.RoundTripTime : 0;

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

            EnetRuntime.EnsureInitialized(_log);
            Address address = default;
            if (!address.SetHost(host))
            {
                throw new InvalidOperationException($"Could not resolve host '{host}'.");
            }

            address.Port = checked((ushort)port);
            Host clientHost = new Host();
            try
            {
                clientHost.Create();
                Peer peer = clientHost.Connect(address, ProtocolInfo.ChannelCount, ProtocolInfo.EnetConnectionMagic);
                if (!peer.IsSet)
                {
                    throw new InvalidOperationException($"Could not connect to {host}:{port}.");
                }

                peer.Timeout(DisconnectTimeoutLimit, DisconnectTimeoutMinMs, DisconnectTimeoutMaxMs);
                _host = clientHost;
                _peer = peer;
                _hasPeer = true;
                _pendingHello = hello;
                _pendingFatalError = null;
                _disconnecting = false;
                _lastActivityOrPongLocalMs = _nowMs();
                Clock.Reset();
                State = ConnectionState.Connecting;
                _log.Info($"Connecting to {host}:{port}.");
            }
            catch
            {
                clientHost.Dispose();
                State = ConnectionState.Disconnected;
                _pendingHello = null;
                _hasPeer = false;
                throw;
            }
        }

        /// <summary>Sends a packet on its channel. Ignored when not connected.</summary>
        public void Send(IXcPacket packet)
        {
            if (!_hasPeer || State != ConnectionState.Connected || _disconnecting)
            {
                _log.Warn($"Dropped {packet.Id}: not connected.");
                return;
            }

            SendRaw(packet);
        }

        /// <summary>Processes network events and sends clock sync pings. Call every frame.</summary>
        public void Poll()
        {
            if (_disposed || _host == null)
            {
                return;
            }

            bool polled = false;
            while (_host != null)
            {
                int result = polled ? _host.CheckEvents(out Event ev) : _host.Service(0, out ev);
                polled = true;
                if (result <= 0)
                {
                    break;
                }

                HandleEvent(ev);
                if (ev.Type == EventType.Disconnect || ev.Type == EventType.Timeout)
                {
                    break;
                }
            }

            if (State == ConnectionState.Connected && !_disconnecting)
            {
                long nowMs = _nowMs();
                if (nowMs - _lastActivityOrPongLocalMs > HealthCheckTimeoutMs)
                {
                    HandleHealthCheckTimeout();
                    return;
                }

                if (nowMs >= _nextPingLocalMs)
                {
                    SendPing();
                }
            }
        }

        /// <summary>Closes the connection gracefully.</summary>
        public void Disconnect()
        {
            if (!_hasPeer || _host == null || _disconnecting)
            {
                return;
            }

            _disconnecting = true;
            _peer.Disconnect(0);
            _host.Flush();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _disconnecting = false;
            if (_hasPeer && _peer.IsSet)
            {
                _peer.Reset();
            }

            _hasPeer = false;
            _host?.Dispose();
            _host = null;
            _pendingHello = null;
            _pendingFatalError = null;
            State = ConnectionState.Disconnected;
        }

        private void HandleEvent(Event ev)
        {
            switch (ev.Type)
            {
                case EventType.Connect:
                    OnPeerConnected(ev.Peer);
                    break;
                case EventType.Receive:
                    OnReceive(ev.Packet);
                    break;
                case EventType.Disconnect:
                    OnPeerDisconnected(ev.Data, timedOut: false);
                    break;
                case EventType.Timeout:
                    OnPeerDisconnected(ev.Data, timedOut: true);
                    break;
            }
        }

        private void SendRaw(IXcPacket packet)
        {
            if (!_hasPeer || !_peer.IsSet || _host == null)
            {
                return;
            }

            byte[] encoded = _serializer.Encode(packet);
            Packet enetPacket = default;
            enetPacket.Create(encoded, ToPacketFlags(packet.Channel));
            _peer.Send((byte)packet.Channel, ref enetPacket);
            _host.Flush();
        }

        private void OnPeerConnected(Peer peer)
        {
            if (State != ConnectionState.Connecting)
            {
                return;
            }

            _peer = peer;
            _hasPeer = true;
            State = ConnectionState.Handshaking;
            if (_pendingHello != null)
            {
                SendRaw(_pendingHello);
            }
        }

        private void OnPeerDisconnected(uint data, bool timedOut)
        {
            ErrorPacket? reason = _pendingFatalError ?? BuildReasonFromCode(data);
            if (reason == null && timedOut)
            {
                reason = new ErrorPacket
                {
                    Code = ErrorCode.Timeout,
                    Message = "Connection timed out (lost connection to server).",
                    IsFatal = true,
                };
            }

            _disconnecting = false;
            _pendingFatalError = null;
            _pendingHello = null;
            _hasPeer = false;
            _host?.Dispose();
            _host = null;
            State = ConnectionState.Disconnected;
            PlayerId = 0;
            ServerVersion = string.Empty;
            string kind = timedOut ? "Timeout" : "Disconnected";
            _log.Info($"{kind}{(reason != null ? ": " + reason.Code + " - " + reason.Message : string.Empty)}.");
            InvokeSafe(() => Disconnected?.Invoke(reason), nameof(Disconnected));
        }

        private void HandleHealthCheckTimeout()
        {
            if (_hasPeer && _peer.IsSet)
            {
                _peer.Reset();
            }

            _disconnecting = false;
            _pendingFatalError = null;
            _pendingHello = null;
            _hasPeer = false;
            _host?.Dispose();
            _host = null;
            State = ConnectionState.Disconnected;
            PlayerId = 0;
            ServerVersion = string.Empty;

            var reason = new ErrorPacket
            {
                Code = ErrorCode.Timeout,
                Message = "Connection timed out (no response from server for 20s).",
                IsFatal = true,
            };
            _log.Warn($"Health check timeout: {reason.Message}");
            InvokeSafe(() => Disconnected?.Invoke(reason), nameof(Disconnected));
        }

        private void OnReceive(Packet enetPacket)
        {
            IXcPacket packet;
            try
            {
                int length = enetPacket.Length;
                if (length <= 0 || length > _receiveBuffer.Length)
                {
                    _log.Warn($"Dropped packet of invalid size ({length} bytes).");
                    return;
                }

                enetPacket.CopyTo(_receiveBuffer);
                packet = _serializer.Decode(_receiveBuffer, 0, length);
            }
            catch (XcProtocolException ex)
            {
                _log.Warn($"Dropped invalid packet from server: {ex.Message}");
                return;
            }
            finally
            {
                enetPacket.Dispose();
            }

            _lastActivityOrPongLocalMs = _nowMs();

            if (packet is ErrorPacket error && error.IsFatal)
            {
                _pendingFatalError = error;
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

            if (packet is XC.Protocol.Packets.Connection.PongPacket pong)
            {
                Clock.AddSample(pong.ClientTimeMs, pong.ServerTimeMs, _nowMs());
            }

            InvokeSafe(() => PacketReceived?.Invoke(packet), nameof(PacketReceived));
        }

        private void HandleWelcome(WelcomePacket welcome)
        {
            long nowMs = _nowMs();
            PlayerId = welcome.PlayerId;
            ServerVersion = welcome.ServerVersion;
            _pendingHello = null;
            State = ConnectionState.Connected;
            _pingsSent = 0;
            _lastActivityOrPongLocalMs = nowMs;
            _nextPingLocalMs = nowMs;
            _log.Info($"Connected as player {PlayerId} (server {ServerVersion}).");
            InvokeSafe(() => Connected?.Invoke(), nameof(Connected));
        }

        private void SendPing()
        {
            long nowMs = _nowMs();
            Send(new XC.Protocol.Packets.Connection.PingPacket { ClientTimeMs = nowMs });
            _pingsSent++;

            // A quick burst gives a usable estimate within ~1 s, then we keep it fresh slowly.
            int intervalMs = _pingsSent < InitialPingCount ? InitialPingIntervalMs : SteadyPingIntervalMs;
            _nextPingLocalMs = nowMs + intervalMs;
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

        private static ErrorPacket? BuildReasonFromCode(uint data)
        {
            if (data == 0)
            {
                return null;
            }

            ErrorCode code = (ErrorCode)data;
            return new ErrorPacket { Code = code, Message = code.ToString(), IsFatal = true };
        }

        private static PacketFlags ToPacketFlags(DeliveryChannel channel) => channel switch
        {
            DeliveryChannel.ReliableOrdered => PacketFlags.Reliable,
            DeliveryChannel.ReliableUnordered => PacketFlags.Reliable,
            DeliveryChannel.Sequenced => PacketFlags.None,
            DeliveryChannel.Voice => PacketFlags.None,
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };
    }
}
