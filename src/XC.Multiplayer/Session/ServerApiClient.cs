#nullable enable
using System;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace XC.Multiplayer.Session
{
    /// <summary>REST calls to the XC server (docs/protocol.md#5-rest).</summary>
    internal sealed class ServerApiClient : IDisposable
    {
        private const int RequestTimeoutSec = 10;

        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(RequestTimeoutSec) };

        /// <summary>GET /status → (protocol version, UDP port).</summary>
        public async Task<(int ProtocolVersion, int UdpPort)> GetStatusAsync(string baseUrl)
        {
            JObject json = JObject.Parse(await _http.GetStringAsync(Combine(baseUrl, "status")).ConfigureAwait(false));
            return (json.Value<int>("protocolVersion"), json.Value<int>("udpPort"));
        }

        /// <summary>POST /rooms → (code, host key, UDP port).</summary>
        public async Task<(string Code, string HostKey, int UdpPort)> CreateRoomAsync(string baseUrl)
        {
            using HttpResponseMessage response = await _http.PostAsync(Combine(baseUrl, "rooms"), new StringContent(string.Empty)).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Server answered {(int)response.StatusCode}: {body}");
            }

            JObject json = JObject.Parse(body);
            return (json.Value<string>("code") ?? string.Empty, json.Value<string>("hostKey") ?? string.Empty, json.Value<int>("udpPort"));
        }

        public void Dispose() => _http.Dispose();

        private static string Combine(string baseUrl, string path) => baseUrl.TrimEnd('/') + "/" + path;
    }
}
