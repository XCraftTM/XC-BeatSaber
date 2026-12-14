#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using XC.Protocol;
using XC.Protocol.Models;
using XC.Protocol.Packets.Connection;
using XC.UI.Components;
using Zenject;

namespace XC.Core.Networking
{
    /// <summary>Snapshot of REST + ENet reachability for one XC server URL.</summary>
    public sealed class XcServerHealthSnapshot
    {
        /// <summary>Creates a health snapshot.</summary>
        public XcServerHealthSnapshot(
            string serverUrl,
            XcEndpointHealth rest,
            string restDetail,
            int restLatencyMs,
            XcEndpointHealth enet,
            string enetDetail,
            int enetLatencyMs,
            int udpPort,
            int protocolVersion)
        {
            ServerUrl = serverUrl;
            Rest = rest;
            RestDetail = restDetail;
            RestLatencyMs = restLatencyMs;
            Enet = enet;
            EnetDetail = enetDetail;
            EnetLatencyMs = enetLatencyMs;
            UdpPort = udpPort;
            ProtocolVersion = protocolVersion;
        }

        /// <summary>Default checking snapshot for a URL not yet probed.</summary>
        public static XcServerHealthSnapshot Checking(string url) => new XcServerHealthSnapshot(
            url,
            XcEndpointHealth.Checking,
            "Checking REST endpoint...",
            -1,
            XcEndpointHealth.Checking,
            "Waiting for REST status...",
            -1,
            0,
            0);

        /// <summary>Target server base URL.</summary>
        public string ServerUrl { get; }

        /// <summary>REST reachability state.</summary>
        public XcEndpointHealth Rest { get; }

        /// <summary>Human-readable REST status description.</summary>
        public string RestDetail { get; }

        /// <summary>Measured REST round-trip latency in ms (-1 when unavailable).</summary>
        public int RestLatencyMs { get; }

        /// <summary>ENet UDP reachability state.</summary>
        public XcEndpointHealth Enet { get; }

        /// <summary>Human-readable ENet status description.</summary>
        public string EnetDetail { get; }

        /// <summary>Measured ENet handshake latency in ms (-1 when unavailable).</summary>
        public int EnetLatencyMs { get; }

        /// <summary>UDP port reported by <c>GET /status</c>.</summary>
        public int UdpPort { get; }

        /// <summary>Protocol version reported by <c>GET /status</c>.</summary>
        public int ProtocolVersion { get; }
    }

    /// <summary>
    /// Shared automatic server health probe service for REST (<c>GET /status</c>) and ENet (UDP).
    /// Probes automatically every 12 seconds ONLY while at least one visible screen holds a watcher handle.
    /// </summary>
    public interface IXcServerHealthService
    {
        /// <summary>Raised on the Unity main thread whenever any watched server snapshot changes.</summary>
        event Action<XcServerHealthSnapshot>? Changed;

        /// <summary>Returns the latest cached snapshot for <paramref name="serverUrl"/>.</summary>
        XcServerHealthSnapshot GetSnapshot(string serverUrl);

        /// <summary>
        /// Registers an active UI watcher for the URL returned by <paramref name="urlProvider"/>.
        /// Dispose the returned handle when the screen deactivates so background probing stops cleanly.
        /// </summary>
        IDisposable Watch(Func<string> urlProvider);

        /// <summary>Triggers an immediate re-check of <paramref name="serverUrl"/>.</summary>
        void ProbeNow(string serverUrl);
    }

    /// <summary>Main-thread-driven REST + ENet periodic health checker (12s interval while watched).</summary>
    internal sealed class XcServerHealthService : IXcServerHealthService, ITickable, IDisposable
    {
        private const float ProbeIntervalSec = 12f;
        private const int RestTimeoutMs = 4000;
        private const long EnetTimeoutMs = 3500;

        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(RestTimeoutMs) };
        private readonly List<Func<string>> _watchers = new List<Func<string>>();
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        private XcConnection? _activeEnetProbe;
        private Entry? _activeEnetEntry;
        private Stopwatch? _activeEnetSw;
        private int _activeEnetPort;
        private bool _disposed;

        /// <inheritdoc />
        public event Action<XcServerHealthSnapshot>? Changed;

        /// <inheritdoc />
        public XcServerHealthSnapshot GetSnapshot(string serverUrl)
        {
            string url = Normalize(serverUrl);
            return _entries.TryGetValue(url, out Entry? e) ? e.Snapshot : XcServerHealthSnapshot.Checking(url);
        }

        /// <inheritdoc />
        public IDisposable Watch(Func<string> urlProvider)
        {
            _watchers.Add(urlProvider);
            string url = Normalize(urlProvider());
            if (!string.IsNullOrEmpty(url))
            {
                Entry entry = GetOrCreate(url);
                // If stale or never checked, probe promptly on the next tick.
                if (entry.LastProbeStartedAt < 0f || (UnityEngine.Time.unscaledTime - entry.LastProbeStartedAt) >= ProbeIntervalSec)
                {
                    entry.NextProbeAt = 0f;
                }
            }

            return new WatchHandle(this, urlProvider);
        }

        /// <inheritdoc />
        public void ProbeNow(string serverUrl)
        {
            string url = Normalize(serverUrl);
            if (string.IsNullOrEmpty(url))
            {
                return;
            }

            Entry entry = GetOrCreate(url);
            entry.NextProbeAt = 0f;
            if (!entry.RestInFlight && _activeEnetEntry != entry)
            {
                entry.Snapshot = XcServerHealthSnapshot.Checking(url);
                Changed?.Invoke(entry.Snapshot);
            }
        }

        /// <inheritdoc />
        public void Tick()
        {
            if (_disposed)
            {
                return;
            }

            // 1. Advance any running main-thread ENet probe.
            PollActiveEnetProbe();

            // 2. If nobody is watching, do not schedule any new network probes.
            if (_watchers.Count == 0)
            {
                return;
            }

            float now = UnityEngine.Time.unscaledTime;
            var activeUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _watchers.Count; i++)
            {
                string url = Normalize(_watchers[i]());
                if (!string.IsNullOrEmpty(url))
                {
                    activeUrls.Add(url);
                }
            }

            foreach (string url in activeUrls)
            {
                Entry entry = GetOrCreate(url);

                // Pick up completed REST probe result on the main thread.
                if (entry.RestCompleted)
                {
                    ConsumeRestResult(entry);
                }

                // Start ENet probe if queued and no other ENet probe is running.
                if (entry.PendingEnetPort > 0 && _activeEnetProbe == null)
                {
                    StartEnetProbe(entry, entry.PendingEnetPort);
                    entry.PendingEnetPort = 0;
                }

                // Kick off a new periodic probe when due.
                if (!entry.RestInFlight && _activeEnetEntry != entry && entry.PendingEnetPort == 0 && now >= entry.NextProbeAt)
                {
                    StartRestProbe(entry, now);
                }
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
            CancelActiveEnetProbe();
            _http.Dispose();
        }

        private Entry GetOrCreate(string url)
        {
            if (!_entries.TryGetValue(url, out Entry? entry))
            {
                entry = new Entry(url);
                _entries[url] = entry;
            }

            return entry;
        }

        private void StartRestProbe(Entry entry, float now)
        {
            entry.RestInFlight = true;
            entry.RestCompleted = false;
            entry.LastProbeStartedAt = now;
            entry.NextProbeAt = now + ProbeIntervalSec;

            string url = entry.Url;
            _ = Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    string statusUrl = url.TrimEnd('/') + "/status";
                    string body = await _http.GetStringAsync(statusUrl).ConfigureAwait(false);
                    sw.Stop();
                    JObject json = JObject.Parse(body);
                    int protocol = json.Value<int>("protocolVersion");
                    int udpPort = json.Value<int>("udpPort");
                    entry.RestOk = true;
                    entry.RestProtocol = protocol;
                    entry.RestUdpPort = udpPort;
                    entry.RestMs = (int)sw.ElapsedMilliseconds;
                    entry.RestError = null;
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    entry.RestOk = false;
                    entry.RestMs = -1;
                    entry.RestError = SummarizeHttpError(ex);
                }
                finally
                {
                    entry.RestInFlight = false;
                    entry.RestCompleted = true;
                }
            });
        }

        private void ConsumeRestResult(Entry entry)
        {
            entry.RestCompleted = false;

            if (!entry.RestOk)
            {
                string err = entry.RestError ?? "Server unreachable";
                entry.Snapshot = new XcServerHealthSnapshot(
                    entry.Url,
                    XcEndpointHealth.Offline,
                    err,
                    -1,
                    XcEndpointHealth.Offline,
                    "Unavailable (REST unreachable)",
                    -1,
                    0,
                    0);
                Changed?.Invoke(entry.Snapshot);
                return;
            }

            if (entry.RestProtocol != ProtocolInfo.ProtocolVersion)
            {
                string mismatch = $"Protocol mismatch (server v{entry.RestProtocol}, client v{ProtocolInfo.ProtocolVersion})";
                entry.Snapshot = new XcServerHealthSnapshot(
                    entry.Url,
                    XcEndpointHealth.Offline,
                    mismatch,
                    entry.RestMs,
                    XcEndpointHealth.Offline,
                    "Update required",
                    -1,
                    entry.RestUdpPort,
                    entry.RestProtocol);
                Changed?.Invoke(entry.Snapshot);
                return;
            }

            // REST succeeded! Keep previous ENet state while refreshing ENet so the dot doesn't flicker.
            XcEndpointHealth prevEnet = entry.Snapshot.Enet;
            string prevEnetDetail = prevEnet == XcEndpointHealth.Checking ? "Checking ENet UDP..." : entry.Snapshot.EnetDetail;
            entry.Snapshot = new XcServerHealthSnapshot(
                entry.Url,
                XcEndpointHealth.Online,
                $"Online ({entry.RestMs} ms, protocol v{entry.RestProtocol})",
                entry.RestMs,
                prevEnet,
                prevEnetDetail,
                entry.Snapshot.EnetLatencyMs,
                entry.RestUdpPort,
                entry.RestProtocol);
            Changed?.Invoke(entry.Snapshot);

            if (entry.RestUdpPort > 0)
            {
                entry.PendingEnetPort = entry.RestUdpPort;
            }
        }

        private void StartEnetProbe(Entry entry, int udpPort)
        {
            try
            {
                string host = new Uri(entry.Url).Host;
                var probe = new XcConnection(SilentNetworkLog.Instance);
                var hello = new HelloPacket
                {
                    ProtocolVersion = ProtocolInfo.ProtocolVersion,
                    Platform = Platform.Unknown,
                    UserId = "health-" + Guid.NewGuid().ToString("N"),
                    UserName = "XCHealthProbe",
                    ModVersion = typeof(XcServerHealthService).Assembly.GetName().Version?.ToString(3) ?? "0.3.0",
                };
                probe.Connect(host, udpPort, hello);
                _activeEnetProbe = probe;
                _activeEnetEntry = entry;
                _activeEnetPort = udpPort;
                _activeEnetSw = Stopwatch.StartNew();
            }
            catch (Exception ex)
            {
                FinishEnetProbe(entry, XcEndpointHealth.Offline, $"ENet error: {ex.Message}", -1);
            }
        }

        private void PollActiveEnetProbe()
        {
            if (_activeEnetProbe == null || _activeEnetEntry == null || _activeEnetSw == null)
            {
                return;
            }

            Entry entry = _activeEnetEntry;
            try
            {
                _activeEnetProbe.Poll();
                if (_activeEnetProbe.State == ConnectionState.Connected)
                {
                    int ms = _activeEnetProbe.PingMs > 0 ? _activeEnetProbe.PingMs : (int)_activeEnetSw.ElapsedMilliseconds;
                    int port = _activeEnetPort;
                    CancelActiveEnetProbe();
                    FinishEnetProbe(entry, XcEndpointHealth.Online, $"Online (UDP {port}, {ms} ms)", ms);
                    return;
                }

                if (_activeEnetProbe.State == ConnectionState.Disconnected)
                {
                    int port = _activeEnetPort;
                    CancelActiveEnetProbe();
                    FinishEnetProbe(entry, XcEndpointHealth.Offline, $"UDP {port} disconnected", -1);
                    return;
                }

                if (_activeEnetSw.ElapsedMilliseconds >= EnetTimeoutMs)
                {
                    int port = _activeEnetPort;
                    CancelActiveEnetProbe();
                    FinishEnetProbe(entry, XcEndpointHealth.Offline, $"UDP {port} timed out (firewall/NAT?)", -1);
                }
            }
            catch (Exception ex)
            {
                CancelActiveEnetProbe();
                FinishEnetProbe(entry, XcEndpointHealth.Offline, $"ENet error: {ex.Message}", -1);
            }
        }

        private void FinishEnetProbe(Entry entry, XcEndpointHealth enet, string enetDetail, int enetMs)
        {
            XcServerHealthSnapshot cur = entry.Snapshot;
            entry.Snapshot = new XcServerHealthSnapshot(
                entry.Url,
                cur.Rest,
                cur.RestDetail,
                cur.RestLatencyMs,
                enet,
                enetDetail,
                enetMs,
                cur.UdpPort,
                cur.ProtocolVersion);
            entry.NextProbeAt = UnityEngine.Time.unscaledTime + ProbeIntervalSec;
            Changed?.Invoke(entry.Snapshot);
        }

        private void CancelActiveEnetProbe()
        {
            if (_activeEnetProbe != null)
            {
                try
                {
                    _activeEnetProbe.Disconnect();
                    _activeEnetProbe.Dispose();
                }
                catch
                {
                    // Best-effort cleanup of probe socket.
                }

                _activeEnetProbe = null;
            }

            _activeEnetEntry = null;
            _activeEnetSw = null;
        }

        private static string Normalize(string? url) => (url ?? string.Empty).Trim().TrimEnd('/');

        private static string SummarizeHttpError(Exception ex)
        {
            if (ex is TaskCanceledException)
            {
                return "Timed out (4s)";
            }

            Exception root = ex is AggregateException agg && agg.InnerException != null ? agg.InnerException : ex;
            while (root.InnerException != null)
            {
                root = root.InnerException;
            }

            string msg = root.Message;
            return msg.Length > 64 ? msg.Substring(0, 61) + "..." : msg;
        }

        private sealed class Entry
        {
            public Entry(string url)
            {
                Url = url;
                Snapshot = XcServerHealthSnapshot.Checking(url);
            }

            public string Url { get; }
            public XcServerHealthSnapshot Snapshot { get; set; }
            public float LastProbeStartedAt { get; set; } = -1f;
            public float NextProbeAt { get; set; }
            public volatile bool RestInFlight;
            public volatile bool RestCompleted;
            public bool RestOk;
            public int RestProtocol;
            public int RestUdpPort;
            public int RestMs;
            public string? RestError;
            public int PendingEnetPort;
        }

        private sealed class WatchHandle : IDisposable
        {
            private readonly XcServerHealthService _owner;
            private readonly Func<string> _provider;
            private bool _disposed;

            public WatchHandle(XcServerHealthService owner, Func<string> provider)
            {
                _owner = owner;
                _provider = provider;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _owner._watchers.Remove(_provider);
                if (_owner._watchers.Count == 0)
                {
                    _owner.CancelActiveEnetProbe();
                }
            }
        }

        private sealed class SilentNetworkLog : IXcNetworkLog
        {
            public static readonly SilentNetworkLog Instance = new SilentNetworkLog();

            public void Debug(string message) { }
            public void Info(string message) { }
            public void Warn(string message) { }
        }
    }
}
