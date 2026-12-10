#nullable enable
using System;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace XC.Voice.Session
{
    /// <summary>Minimal REST helper to discover the server's UDP port and protocol version via GET /status.</summary>
    internal sealed class VoiceServerApi : IDisposable
    {
        private const int TimeoutSec = 10;

        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(TimeoutSec) };

        public async Task<(int ProtocolVersion, int UdpPort)> GetStatusAsync(string baseUrl)
        {
            string url = baseUrl.TrimEnd('/') + "/status";
            JObject json = JObject.Parse(await _http.GetStringAsync(url).ConfigureAwait(false));
            return (json.Value<int>("protocolVersion"), json.Value<int>("udpPort"));
        }

        public void Dispose() => _http.Dispose();
    }
}
