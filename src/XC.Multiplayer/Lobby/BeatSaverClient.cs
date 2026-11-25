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
        public async Task<string> DownloadAsync(string hash, string customLevelsPath)
        {
            JObject map = JObject.Parse(await _http.GetStringAsync($"{ApiBaseUrl}/maps/hash/{hash.ToLowerInvariant()}").ConfigureAwait(false));
            JToken version = map["versions"]?.FirstOrDefault(v => string.Equals(v.Value<string>("hash"), hash, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("BeatSaver has no version with this hash.");
            string url = version.Value<string>("downloadURL") ?? throw new InvalidOperationException("No download URL.");

            byte[] zip = await _http.GetByteArrayAsync(url).ConfigureAwait(false);
            if (zip.Length > MaxZipBytes)
            {
                throw new InvalidOperationException("Map archive is too large.");
            }

            string folderName = SafeFolderName($"{map.Value<string>("id")} ({map["metadata"]?.Value<string>("songName")} - {map["metadata"]?.Value<string>("levelAuthorName")})");
            string target = Path.Combine(customLevelsPath, folderName);
            Extract(zip, target);
            return target;
        }

        public void Dispose() => _http.Dispose();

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
