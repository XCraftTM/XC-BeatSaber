#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using ENet;
using EnetHost = ENet.Host;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Serialization;
using XC.Server.Configuration;
using XC.Server.Hub;

namespace XC.Server.Transport
{
    /// <summary>
    /// ENet UDP endpoint shared across PC (C#) and Quest (C++) clients. Turns network
    /// events into <see cref="ServerHub"/> calls and implements <see cref="IPacketSink"/>.
    /// </summary>
    /// <remarks>
    /// ENet is not thread-safe, so every ENet call (Service, Send, Disconnect, Flush) runs
    /// exclusively on the background loop thread. Callers from any thread (including HTTP
    /// endpoints like PUT /maps) enqueue outgoing work onto <see cref="_outgoing"/>.
    /// </remarks>
    public sealed class UdpTransport : BackgroundService, IPacketSink
    {
        private const int PollIntervalMs = 5;
        private const uint DisconnectTimeoutLimit = 32;
        private const uint DisconnectTimeoutMinMs = 3_000;
        private const uint DisconnectTimeoutMaxMs = 10_000;

        // ENet lowers Peer.PacketsThrottle (0..1) on packet loss/congestion; below this we
        // drop fire-and-forget updates (poses, scores, voice) so reliable traffic stays healthy.
        private const float CongestedThrottleThreshold = 0.5f;

        private static readonly object LibraryGate = new object();
        private static bool _libraryInitialized;

        private readonly XcServerOptions _options;
        private readonly IServiceProvider _services;
        private readonly ILogger<UdpTransport> _logger;
        private readonly PacketSerializer _decoder = new PacketSerializer();
        private readonly PacketSerializer _encoder = new PacketSerializer();
        private readonly object _encodeGate = new object();
        private readonly byte[] _receiveBuffer = new byte[ProtocolInfo.MaxPacketSizeBytes];
        private readonly TaskCompletionSource<int> _started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Owned exclusively by the ENet loop thread.
        private readonly Dictionary<int, Peer> _peersBySession = new Dictionary<int, Peer>();
        private readonly Dictionary<uint, int> _sessionByPeerId = new Dictionary<uint, int>();

        // Thread-safe bridge between arbitrary callers and the ENet loop thread.
        private readonly ConcurrentQueue<OutgoingCommand> _outgoing = new ConcurrentQueue<OutgoingCommand>();
        private readonly ConcurrentDictionary<int, int> _roundTripsMs = new ConcurrentDictionary<int, int>();

        private long _droppedForCongestion;
        private EnetHost? _host;
        private ServerHub? _hub;
        private int _nextSessionId;

        /// <summary>Creates the transport; called by DI.</summary>
        public UdpTransport(IOptions<XcServerOptions> options, IServiceProvider services, ILogger<UdpTransport> logger)
        {
            _options = options.Value;
            _services = services;
            _logger = logger;
        }

        /// <summary>Completes with the actual UDP port once listening (useful with port 0 in tests).</summary>
        public Task<int> Started => _started.Task;

        /// <summary>Sequenced/Voice packets dropped because the peer was congested (diagnostics).</summary>
        public long DroppedForCongestion => Interlocked.Read(ref _droppedForCongestion);

        /// <inheritdoc />
        public void Send(int sessionId, IXcPacket packet)
        {
            byte[] encoded = Encode(packet);
            _outgoing.Enqueue(OutgoingCommand.SendPacket(sessionId, packet.Channel, encoded));
        }

        /// <inheritdoc />
        public int? GetRoundTripMs(int sessionId) =>
            _roundTripsMs.TryGetValue(sessionId, out int rtt) ? rtt : (int?)null;

        /// <inheritdoc />
        public void Disconnect(int sessionId, ErrorPacket reason)
        {
            reason.IsFatal = true;
            byte[] encoded = Encode(reason);
            _outgoing.Enqueue(OutgoingCommand.DisconnectPeer(sessionId, (uint)reason.Code, encoded));
        }

        /// <inheritdoc />
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _hub = _services.GetRequiredService<ServerHub>();
            EnsureLibraryInitialized();

            int port = _options.UdpPort == 0 ? AllocateEphemeralUdpPort() : _options.UdpPort;
            Address address = default;
            address.Port = checked((ushort)port);
            int peerLimit = Math.Max(_options.MaxConnections + 16, 32);

            _host = new EnetHost();
            try
            {
                _host.Create(address, peerLimit, ProtocolInfo.ChannelCount);
            }
            catch (Exception ex)
            {
                var error = new InvalidOperationException($"Could not bind UDP port {port}: {ex.Message}", ex);
                _started.TrySetException(error);
                _host.Dispose();
                _host = null;
                throw error;
            }

            _logger.LogInformation("ENet UDP listening on port {Port}.", port);
            _started.TrySetResult(port);

            try
            {
                await RunLoopAsync(stoppingToken);
            }
            finally
            {
                foreach (Peer peer in _peersBySession.Values)
                {
                    if (peer.IsSet)
                    {
                        peer.DisconnectNow(0);
                    }
                }

                _peersBySession.Clear();
                _sessionByPeerId.Clear();
                _roundTripsMs.Clear();
                _host.Flush();
                _host.Dispose();
                _host = null;
            }
        }

        private async Task RunLoopAsync(CancellationToken stoppingToken)
        {
            long tickIntervalMs = Math.Max(1, _options.TickIntervalMs);
            long nextTickMs = Environment.TickCount64;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    DrainOutgoing();
                    ServiceIncoming();
                    DrainOutgoing();

                    long nowMs = Environment.TickCount64;
                    if (nowMs >= nextTickMs)
                    {
                        UpdateRoundTrips();
                        _hub!.Tick();
                        DrainOutgoing();
                        nextTickMs = nowMs + tickIntervalMs;
                    }
                }
                catch (Exception ex)
                {
                    // Never let an unexpected error terminate the background transport loop.
                    _logger.LogError(ex, "UDP transport loop iteration failed.");
                }

                try
                {
                    await Task.Delay(PollIntervalMs, stoppingToken);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }
        }

        private void ServiceIncoming()
        {
            if (_host == null)
            {
                return;
            }

            bool polled = false;
            while (true)
            {
                int result = polled ? _host.CheckEvents(out Event ev) : _host.Service(0, out ev);
                polled = true;
                if (result <= 0)
                {
                    break;
                }

                switch (ev.Type)
                {
                    case EventType.Connect:
                        OnConnect(ev.Peer, ev.Data);
                        break;
                    case EventType.Receive:
                        OnReceive(ev.Peer, ev.Packet);
                        break;
                    case EventType.Disconnect:
                    case EventType.Timeout:
                        OnDisconnect(ev.Peer);
                        break;
                }
            }
        }

        private void DrainOutgoing()
        {
            if (_host == null || _outgoing.IsEmpty)
            {
                return;
            }

            bool sentAny = false;
            while (_outgoing.TryDequeue(out OutgoingCommand cmd))
            {
                if (!_peersBySession.TryGetValue(cmd.SessionId, out Peer peer) || !peer.IsSet)
                {
                    continue;
                }

                if (cmd.IsDisconnect)
                {
                    Packet reasonPacket = default;
                    reasonPacket.Create(cmd.Payload, PacketFlags.Reliable);
                    peer.Send((byte)DeliveryChannel.ReliableOrdered, ref reasonPacket);
                    peer.DisconnectLater(cmd.DisconnectCode);
                    _peersBySession.Remove(cmd.SessionId);
                    _sessionByPeerId.Remove(peer.ID);
                    _roundTripsMs.TryRemove(cmd.SessionId, out _);
                    sentAny = true;
                    continue;
                }

                bool droppable = cmd.Channel == DeliveryChannel.Sequenced || cmd.Channel == DeliveryChannel.Voice;
                if (droppable && peer.PacketsThrottle < CongestedThrottleThreshold)
                {
                    Interlocked.Increment(ref _droppedForCongestion);
                    continue;
                }

                Packet enetPacket = default;
                enetPacket.Create(cmd.Payload, ToPacketFlags(cmd.Channel));
                peer.Send((byte)cmd.Channel, ref enetPacket);
                sentAny = true;
            }

            if (sentAny)
            {
                _host.Flush();
            }
        }

        private void OnConnect(Peer peer, uint connectData)
        {
            if (connectData != ProtocolInfo.EnetConnectionMagic)
            {
                peer.DisconnectNow((uint)ErrorCode.IncompatibleProtocol);
                return;
            }

            if (_peersBySession.Count >= _options.MaxConnections)
            {
                peer.DisconnectNow((uint)ErrorCode.ServerFull);
                return;
            }

            peer.Timeout(DisconnectTimeoutLimit, DisconnectTimeoutMinMs, DisconnectTimeoutMaxMs);
            int sessionId = Interlocked.Increment(ref _nextSessionId);
            _peersBySession[sessionId] = peer;
            _sessionByPeerId[peer.ID] = sessionId;
            _roundTripsMs[sessionId] = (int)peer.RoundTripTime;
            string remoteIp = peer.IsSet ? (peer.IP ?? string.Empty) : string.Empty;
            _hub!.OnConnected(sessionId, remoteIp);
        }

        private void OnDisconnect(Peer peer)
        {
            if (!_sessionByPeerId.TryGetValue(peer.ID, out int sessionId))
            {
                return;
            }

            _sessionByPeerId.Remove(peer.ID);
            _peersBySession.Remove(sessionId);
            _roundTripsMs.TryRemove(sessionId, out _);
            _hub!.OnDisconnected(sessionId);
        }

        private void OnReceive(Peer peer, Packet enetPacket)
        {
            if (!_sessionByPeerId.TryGetValue(peer.ID, out int sessionId))
            {
                enetPacket.Dispose();
                return;
            }

            IXcPacket packet;
            try
            {
                int length = enetPacket.Length;
                if (length <= 0 || length > _receiveBuffer.Length)
                {
                    _hub!.OnInvalidPacket(sessionId, $"Invalid packet size {length}.");
                    return;
                }

                enetPacket.CopyTo(_receiveBuffer);
                packet = _decoder.Decode(_receiveBuffer, 0, length);
            }
            catch (XcProtocolException ex)
            {
                _hub!.OnInvalidPacket(sessionId, ex.Message);
                return;
            }
            finally
            {
                enetPacket.Dispose();
            }

            _hub!.OnPacket(sessionId, packet);
        }

        private void UpdateRoundTrips()
        {
            foreach (KeyValuePair<int, Peer> pair in _peersBySession)
            {
                if (pair.Value.IsSet)
                {
                    _roundTripsMs[pair.Key] = (int)pair.Value.RoundTripTime;
                }
            }
        }

        private byte[] Encode(IXcPacket packet)
        {
            lock (_encodeGate)
            {
                return _encoder.Encode(packet);
            }
        }

        private static void EnsureLibraryInitialized()
        {
            if (_libraryInitialized)
            {
                return;
            }

            lock (LibraryGate)
            {
                if (_libraryInitialized)
                {
                    return;
                }

                if (!Library.Initialize())
                {
                    throw new InvalidOperationException("Failed to initialize native ENet library.");
                }

                _libraryInitialized = true;
            }
        }

        private static int AllocateEphemeralUdpPort()
        {
            using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            return ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        }

        private static PacketFlags ToPacketFlags(DeliveryChannel channel) => channel switch
        {
            DeliveryChannel.ReliableOrdered => PacketFlags.Reliable,
            DeliveryChannel.ReliableUnordered => PacketFlags.Reliable,
            DeliveryChannel.Sequenced => PacketFlags.None,
            DeliveryChannel.Voice => PacketFlags.None,
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };

        private readonly struct OutgoingCommand
        {
            private OutgoingCommand(int sessionId, DeliveryChannel channel, byte[] payload, bool isDisconnect, uint disconnectCode)
            {
                SessionId = sessionId;
                Channel = channel;
                Payload = payload;
                IsDisconnect = isDisconnect;
                DisconnectCode = disconnectCode;
            }

            public int SessionId { get; }

            public DeliveryChannel Channel { get; }

            public byte[] Payload { get; }

            public bool IsDisconnect { get; }

            public uint DisconnectCode { get; }

            public static OutgoingCommand SendPacket(int sessionId, DeliveryChannel channel, byte[] payload) =>
                new OutgoingCommand(sessionId, channel, payload, isDisconnect: false, disconnectCode: 0);

            public static OutgoingCommand DisconnectPeer(int sessionId, uint code, byte[] reasonPayload) =>
                new OutgoingCommand(sessionId, DeliveryChannel.ReliableOrdered, reasonPayload, isDisconnect: true, disconnectCode: code);
        }
    }
}
