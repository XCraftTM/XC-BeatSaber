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
        private const int MapTransferTimeoutSec = 120;

        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(RequestTimeoutSec) };
        private readonly HttpClient _transferHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(MapTransferTimeoutSec) };

        /// <summary>GET /status → (protocol version, UDP port).</summary>
        public async Task<(int ProtocolVersion, int UdpPort)> GetStatusAsync(string baseUrl)
        {
            JObject json = JObject.Parse(await _http.GetStringAsync(Combine(baseUrl, "status")).ConfigureAwait(false));
            return (json.Value<int>("protocolVersion"), json.Value<int>("udpPort"));
        }

        /// <summary>POST /rooms → (code, host key, UDP port).</summary>
        public async Task<(string Code, string HostKey, int UdpPort)> CreateRoomAsync(string baseUrl)
        {
            using var empty = new StringContent(string.Empty);
            using HttpResponseMessage response = await _http.PostAsync(Combine(baseUrl, "rooms"), empty).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Server answered {(int)response.StatusCode}: {body}");
            }

            JObject json = JObject.Parse(body);
            return (json.Value<string>("code") ?? string.Empty, json.Value<string>("hostKey") ?? string.Empty, json.Value<int>("udpPort"));
        }

        /// <summary>POST /quickplay → (code, UDP port).</summary>
        public async Task<(string Code, int UdpPort)> QuickPlayAsync(string baseUrl, XC.Protocol.Models.DifficultyMask difficulties)
        {
            string url = Combine(baseUrl, "quickplay?difficulties=" + ((int)difficulties).ToString(System.Globalization.CultureInfo.InvariantCulture));
            using var empty = new StringContent(string.Empty);
            using HttpResponseMessage response = await _http.PostAsync(url, empty).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Server answered {(int)response.StatusCode}: {body}");
            }

            JObject json = JObject.Parse(body);
            return (json.Value<string>("code") ?? string.Empty, json.Value<int>("udpPort"));
        }

        /// <summary>GET /rooms → public rooms.</summary>
        public async Task<System.Collections.Generic.List<PublicRoom>> GetPublicRoomsAsync(string baseUrl)
        {
            JArray rooms = JArray.Parse(await _http.GetStringAsync(Combine(baseUrl, "rooms")).ConfigureAwait(false));
            var result = new System.Collections.Generic.List<PublicRoom>();
            foreach (JToken room in rooms)
            {
                result.Add(new PublicRoom(
                    room.Value<string>("code") ?? string.Empty,
                    room.Value<string>("name") ?? string.Empty,
                    room.Value<string>("kind") == "QuickPlay",
                    room.Value<int>("playerCount"),
                    room.Value<int>("maxPlayers"),
                    room.Value<string>("phase") ?? string.Empty,
                    room.Value<string>("songName"),
                    (XC.Protocol.Models.DifficultyMask)room.Value<int>("difficulties")));
            }

            return result;
        }

        /// <summary>PUT /maps/{hash}?token=… (map sharing: the asked holder uploads).</summary>
        public async Task UploadSharedMapAsync(string baseUrl, string hash, string token, byte[] archive, System.Threading.CancellationToken cancellationToken = default)
        {
            if (!XC.Protocol.Models.LevelRef.IsValidCustomHash(hash))
            {
                throw new ArgumentException("Invalid beatmap hash.", nameof(hash));
            }

            using var content = new ByteArrayContent(archive);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/zip");
            using HttpResponseMessage response = await _transferHttp.PutAsync(Combine(baseUrl, $"maps/{hash}?token={Uri.EscapeDataString(token)}"), content, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }

        /// <summary>GET /maps/{hash} with progress 0..1 (size limited).</summary>
        public async Task<byte[]> DownloadSharedMapAsync(string baseUrl, string hash, long maxBytes, IProgress<float>? progress, System.Threading.CancellationToken cancellationToken = default)
        {
            if (!XC.Protocol.Models.LevelRef.IsValidCustomHash(hash))
            {
                throw new ArgumentException("Invalid beatmap hash.", nameof(hash));
            }

            using HttpResponseMessage response = await _transferHttp.GetAsync(Combine(baseUrl, $"maps/{hash}"), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;
            if (total > maxBytes)
            {
                throw new InvalidOperationException("Shared map is too large.");
            }

            using System.IO.Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var buffer = new System.IO.MemoryStream(total is long known && known > 0 && known <= int.MaxValue ? (int)known : 64 * 1024);
            var chunk = new byte[64 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, 0, chunk.Length, cancellationToken).ConfigureAwait(false)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > maxBytes)
                {
                    throw new InvalidOperationException("Shared map is too large.");
                }

                if (total is long size && size > 0)
                {
                    progress?.Report((float)buffer.Length / size);
                }
            }

            return buffer.ToArray();
        }

        public void Dispose()
        {
            _http.Dispose();
            _transferHttp.Dispose();
        }

        private static string Combine(string baseUrl, string path) => baseUrl.TrimEnd('/') + "/" + path;
    }
}
