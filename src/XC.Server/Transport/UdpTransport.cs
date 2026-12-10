#nullable enable
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using LiteNetLib;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using XC.Protocol;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Protocol.Serialization;
using XC.Server.Configuration;
using XC.Server.Hub;

namespace XC.Server.Transport
{
    /// <summary>
    /// LiteNetLib UDP endpoint. Turns network events into <see cref="ServerHub"/>
    /// calls and implements <see cref="IPacketSink"/> for outgoing packets.
    /// </summary>
    /// <remarks>
    /// All LiteNetLib calls (poll, send, disconnect) happen on the background poll
    /// loop: the hub only sends from OnPacket/Tick, which this loop invokes.
    /// The hub is resolved lazily because hub and transport depend on each other.
    /// </remarks>
    public sealed class UdpTransport : BackgroundService, IPacketSink
    {
        private const int PollIntervalMs = 5;
        private const int DisconnectTimeoutMs = 10_000;

        private readonly XcServerOptions _options;
        private readonly IServiceProvider _services;
        private readonly ILogger<UdpTransport> _logger;
        // More waiting reliable packets than this means the connection cannot keep up.
        private const int CongestedReliableQueue = 32;

        private long _droppedForCongestion;
        private readonly ConcurrentDictionary<int, NetPeer> _peersBySession = new ConcurrentDictionary<int, NetPeer>();

        // Separate serializers: decode on the poll loop, encode under the hub lock.
        private readonly PacketSerializer _decoder = new PacketSerializer();
        private readonly PacketSerializer _encoder = new PacketSerializer();
        private readonly object _encodeGate = new object();
        private readonly TaskCompletionSource<int> _started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        private NetManager? _manager;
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

        /// <inheritdoc />
        public void Send(int sessionId, IXcPacket packet)
        {
            if (!_peersBySession.TryGetValue(sessionId, out NetPeer? peer))
            {
                return;
            }

            // Congestion control (idea from BeatUpRcelyte): while important (reliable) data
            // queues up for a peer, its fire-and-forget updates (poses, live scores) are dropped;
            // newer ones follow a moment later anyway.
            if (packet.Channel == DeliveryChannel.Sequenced && peer.GetPacketsCountInReliableQueue(0, true) > CongestedReliableQueue)
            {
                Interlocked.Increment(ref _droppedForCongestion);
                return;
            }

            peer.Send(Encode(packet), ToDeliveryMethod(packet.Channel));
        }

        /// <summary>Sequenced packets dropped because the peer's reliable queue was congested (diagnostics).</summary>
        public long DroppedForCongestion => Interlocked.Read(ref _droppedForCongestion);

        /// <inheritdoc />
        public int? GetRoundTripMs(int sessionId) =>
            _peersBySession.TryGetValue(sessionId, out NetPeer? peer) ? peer.RoundTripTime : (int?)null;

        /// <inheritdoc />
        public void Disconnect(int sessionId, ErrorPacket reason)
        {
            if (_peersBySession.TryRemove(sessionId, out NetPeer? peer))
            {
                // The reason travels inside the disconnect packet, so it arrives even
                // though queued reliable packets are discarded on disconnect.
                peer.Disconnect(Encode(reason));
            }
        }

        /// <inheritdoc />
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _hub = _services.GetRequiredService<ServerHub>();
            var listener = new EventBasedNetListener();
            _manager = new NetManager(listener)
            {
                AutoRecycle = true,
                DisconnectTimeout = DisconnectTimeoutMs,
                ChannelsCount = 1,
            };
            RegisterEvents(listener);

            if (!_manager.Start(_options.UdpPort))
            {
                var error = new InvalidOperationException($"Could not bind UDP port {_options.UdpPort}.");
                _started.TrySetException(error);
                throw error;
            }

            _logger.LogInformation("UDP listening on port {Port}.", _manager.LocalPort);
            _started.TrySetResult(_manager.LocalPort);

            try
            {
                await RunLoopAsync(stoppingToken);
            }
            finally
            {
                _manager.Stop();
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
                    _manager!.PollEvents();
                    long nowMs = Environment.TickCount64;
                    if (nowMs >= nextTickMs)
                    {
                        _hub!.Tick();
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

        private void RegisterEvents(EventBasedNetListener listener)
        {
            listener.ConnectionRequestEvent += request =>
            {
                if (_manager!.ConnectedPeersCount >= _options.MaxConnections)
                {
                    request.Reject();
                    return;
                }

                request.AcceptIfKey(ProtocolInfo.ConnectionKey);
            };

            listener.PeerConnectedEvent += peer =>
            {
                int sessionId = Interlocked.Increment(ref _nextSessionId);
                peer.Tag = sessionId;
                _peersBySession[sessionId] = peer;
                _hub!.OnConnected(sessionId);
            };

            listener.PeerDisconnectedEvent += (peer, info) =>
            {
                if (peer.Tag is int sessionId)
                {
                    _peersBySession.TryRemove(sessionId, out _);
                    _hub!.OnDisconnected(sessionId);
                }
            };

            listener.NetworkReceiveEvent += (peer, reader, channel, method) => OnReceive(peer, reader);
        }

        private void OnReceive(NetPeer peer, NetPacketReader reader)
        {
            if (!(peer.Tag is int sessionId))
            {
                return;
            }

            IXcPacket packet;
            try
            {
                packet = _decoder.Decode(reader.RawData, reader.UserDataOffset, reader.UserDataSize);
            }
            catch (XcProtocolException ex)
            {
                _hub!.OnInvalidPacket(sessionId, ex.Message);
                return;
            }

            _hub!.OnPacket(sessionId, packet);
        }

        private byte[] Encode(IXcPacket packet)
        {
            lock (_encodeGate)
            {
                return _encoder.Encode(packet);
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
