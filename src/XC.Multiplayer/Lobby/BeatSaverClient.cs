#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Downloads a custom level by hash from BeatSaver (https://api.beatsaver.com).
    /// </summary>
    /// <remarks>
    /// Folder naming follows the usual "&lt;key&gt; (&lt;song&gt; - &lt;mapper&gt;)" convention.
    /// Zip entries are checked to stay inside the target folder ("zip slip"), because
    /// the archive comes from the internet.
    /// </remarks>
    internal sealed class BeatSaverClient : IDisposable
    {
        private const string ApiBaseUrl = "https://api.beatsaver.com";
        private const int TimeoutSec = 60;
        private const long MaxZipBytes = 200L * 1024 * 1024;

        private readonly HttpClient _http;

        public BeatSaverClient()
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(TimeoutSec) };

            // BeatSaver asks API clients for a User-Agent; a generic one, no personal data.
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("XC-BeatSaber/0.1");
        }

        /// <summary>Downloads and extracts the map; returns the folder it was put in.</summary>
        public async Task<string> DownloadAsync(string hash, string customLevelsPath, IProgress<float>? progress = null)
        {
            JObject map = JObject.Parse(await _http.GetStringAsync($"{ApiBaseUrl}/maps/hash/{hash.ToLowerInvariant()}").ConfigureAwait(false));
            JToken version = map["versions"]?.FirstOrDefault(v => string.Equals(v.Value<string>("hash"), hash, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("BeatSaver has no version with this hash.");
            string url = version.Value<string>("downloadURL") ?? throw new InvalidOperationException("No download URL.");

            byte[] zip = await DownloadWithProgressAsync(url, progress).ConfigureAwait(false);

            string folderName = SafeFolderName($"{map.Value<string>("id")} ({map["metadata"]?.Value<string>("songName")} - {map["metadata"]?.Value<string>("levelAuthorName")})");
            string target = Path.Combine(customLevelsPath, folderName);
            Extract(zip, target);
            return target;
        }

        public void Dispose() => _http.Dispose();

        /// <summary>Reads the archive in chunks and reports 0..1 (size limit checked while reading).</summary>
        private async Task<byte[]> DownloadWithProgressAsync(string url, IProgress<float>? progress)
        {
            const int ChunkBytes = 64 * 1024;
            using HttpResponseMessage response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;
            if (total > MaxZipBytes)
            {
                throw new InvalidOperationException("Map archive is too large.");
            }

            using Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var buffer = new MemoryStream(total is long known ? (int)known : ChunkBytes);
            var chunk = new byte[ChunkBytes];
            int read;
            while ((read = await stream.ReadAsync(chunk, 0, chunk.Length).ConfigureAwait(false)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxZipBytes)
                {
                    throw new InvalidOperationException("Map archive is too large.");
                }

                if (total is long size && size > 0)
                {
                    progress?.Report((float)buffer.Length / size);
                }
            }

            return buffer.ToArray();
        }

        private static void Extract(byte[] zip, string target)
        {
            string root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(root);
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            foreach (ZipArchiveEntry entry in archive.Entries.Where(e => e.Name.Length > 0))
            {
                string path = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Archive entry escapes the level folder: {entry.FullName}");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using Stream input = entry.Open();
                using FileStream output = File.Create(path);
                input.CopyTo(output);
            }
        }

        private static string SafeFolderName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
            return cleaned.Length > 100 ? cleaned.Substring(0, 100) : cleaned;
        }
    }
}
