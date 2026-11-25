#nullable enable
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;

namespace XC.FakeClient
{
    /// <summary>Minimal REST client for GET /status and POST /rooms.</summary>
    internal sealed class ServerApi : IDisposable
    {
        private readonly HttpClient _http;

        public ServerApi(string baseUrl)
        {
            _http = new HttpClient { BaseAddress = new Uri(baseUrl + "/"), Timeout = TimeSpan.FromSeconds(10) };
        }

        public async Task<StatusDto> GetStatusAsync() =>
            await _http.GetFromJsonAsync<StatusDto>("status") ?? throw new InvalidOperationException("Empty /status response.");

        public async Task<CreatedRoomDto> CreateRoomAsync()
        {
            HttpResponseMessage response = await _http.PostAsync("rooms", content: null);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<CreatedRoomDto>() ?? throw new InvalidOperationException("Empty /rooms response.");
        }

        public async Task<CreatedRoomDto> QuickPlayAsync(int difficultyMask)
        {
            HttpResponseMessage response = await _http.PostAsync($"quickplay?difficulties={difficultyMask}", content: null);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<CreatedRoomDto>() ?? throw new InvalidOperationException("Empty /quickplay response.");
        }

        public void Dispose() => _http.Dispose();

        internal sealed class StatusDto
        {
            public string Version { get; set; } = string.Empty;

            public int ProtocolVersion { get; set; }

            public int UdpPort { get; set; }
        }

        internal sealed class CreatedRoomDto
        {
            public string Code { get; set; } = string.Empty;

            public string HostKey { get; set; } = string.Empty;

            public int UdpPort { get; set; }
        }
    }
}
