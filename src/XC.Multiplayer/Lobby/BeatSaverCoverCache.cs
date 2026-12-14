#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using XC.Protocol.Models;

namespace XC.Multiplayer.Lobby
{
    /// <summary>Per-difficulty BeatSaver metadata (stats, ranked stars, mod requirements).</summary>
    internal sealed class BeatSaverDiffInfo
    {
        public string Characteristic { get; set; } = "Standard";
        public Difficulty Difficulty { get; set; } = Difficulty.ExpertPlus;
        public float Njs { get; set; }
        public float Nps { get; set; }
        public int Notes { get; set; }
        public int Bombs { get; set; }
        public int Obstacles { get; set; }
        public float? BlStars { get; set; }
        public float? SsStars { get; set; }
        public List<string> Requirements { get; set; } = new List<string>();
    }

    /// <summary>Cached BeatSaver map metadata + optional decoded cover sprite.</summary>
    internal sealed class BeatSaverMapInfo
    {
        public string Hash { get; set; } = string.Empty;
        public string SongName { get; set; } = string.Empty;
        public string SongAuthor { get; set; } = string.Empty;
        public string Mapper { get; set; } = string.Empty;
        public float Bpm { get; set; }
        public float DurationSec { get; set; }
        public bool BlRanked { get; set; }
        public bool SsRanked { get; set; }
        public string? CoverUrl { get; set; }
        public Sprite? CoverSprite { get; set; }
        public List<BeatSaverDiffInfo> Diffs { get; set; } = new List<BeatSaverDiffInfo>();

        public BeatSaverDiffInfo? FindDiff(string characteristic, Difficulty difficulty)
        {
            string wantedChar = string.IsNullOrEmpty(characteristic) ? "Standard" : characteristic;
            return Diffs.FirstOrDefault(d =>
                string.Equals(d.Characteristic, wantedChar, StringComparison.OrdinalIgnoreCase)
                && d.Difficulty == difficulty);
        }

        public IReadOnlyList<Difficulty> DifficultiesFor(string characteristic)
        {
            string wantedChar = string.IsNullOrEmpty(characteristic) ? "Standard" : characteristic;
            return Diffs
                .Where(d => string.Equals(d.Characteristic, wantedChar, StringComparison.OrdinalIgnoreCase))
                .Select(d => d.Difficulty)
                .Distinct()
                .OrderBy(d => d)
                .ToList();
        }
    }

    /// <summary>
    /// Lightweight, bounded in-memory BeatSaver metadata &amp; cover cache for custom maps.
    /// Fetches the ~2 KB map JSON once per hash (providing BPM, duration, per-difficulty stats,
    /// BeatLeader/ScoreSaber ranked stars, and coverURL) and optionally decodes the cover JPEG
    /// for maps not installed locally.
    /// </summary>
    internal static class BeatSaverCoverCache
    {
        private const string ApiBaseUrl = "https://api.beatsaver.com";
        private const int TimeoutSec = 10;
        private const int MaxCoverBytes = 2 * 1024 * 1024;
        private const int MaxEntries = 32;

        private static readonly HttpClient Http = CreateClient();
        private static readonly Dictionary<string, CacheEntry> Cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<string> Order = new Queue<string>();
        private static readonly Dictionary<string, Task<BeatSaverMapInfo?>> InFlightMeta = new Dictionary<string, Task<BeatSaverMapInfo?>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Task<Sprite?>> InFlightCover = new Dictionary<string, Task<Sprite?>>(StringComparer.OrdinalIgnoreCase);

        private sealed class CacheEntry
        {
            public BeatSaverMapInfo? Info;
            public Texture2D? Texture;
            public Sprite? Sprite;
            public bool CoverAttempted;
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(TimeoutSec) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("XC-BeatSaber/0.1");
            return client;
        }

        /// <summary>Synchronous cover cache check (Unity main thread).</summary>
        public static bool TryGetCached(string levelId, out Sprite? sprite)
        {
            sprite = null;
            string? hash = ExtractHash(levelId);
            if (hash == null || !Cache.TryGetValue(hash, out CacheEntry? entry) || !entry.CoverAttempted)
            {
                return false;
            }

            sprite = entry.Sprite;
            return true;
        }

        /// <summary>Synchronous map metadata cache check (Unity main thread).</summary>
        public static bool TryGetMapInfo(string levelId, out BeatSaverMapInfo? info)
        {
            info = null;
            string? hash = ExtractHash(levelId);
            if (hash == null || !Cache.TryGetValue(hash, out CacheEntry? entry))
            {
                return false;
            }

            info = entry.Info;
            return true;
        }

        /// <summary>
        /// Fetches and caches BeatSaver map metadata (and optionally cover artwork) for a custom level id.
        /// Must be called on the Unity main thread.
        /// </summary>
        public static async Task<BeatSaverMapInfo?> GetMapInfoAsync(string levelId, bool fetchCover = false)
        {
            string? hash = ExtractHash(levelId);
            if (hash == null)
            {
                return null;
            }

            BeatSaverMapInfo? info = await FetchMetadataAsync(hash);
            if (info != null && fetchCover)
            {
                info.CoverSprite = await GetCoverSpriteAsync(levelId);
            }

            return info;
        }

        /// <summary>
        /// Fetches and caches the BeatSaver cover Sprite for a custom level id (must be called on
        /// the Unity main thread so Texture2D/Sprite creation runs safely on the main thread).
        /// </summary>
        public static Task<Sprite?> GetCoverSpriteAsync(string levelId)
        {
            string? hash = ExtractHash(levelId);
            if (hash == null)
            {
                return Task.FromResult<Sprite?>(null);
            }

            if (Cache.TryGetValue(hash, out CacheEntry? existing) && existing.CoverAttempted)
            {
                return Task.FromResult(existing.Sprite);
            }

            if (InFlightCover.TryGetValue(hash, out Task<Sprite?>? pending))
            {
                return pending;
            }

            Task<Sprite?> task = FetchAndDecodeCoverAsync(hash);
            InFlightCover[hash] = task;
            return task;
        }

        private static Task<BeatSaverMapInfo?> FetchMetadataAsync(string hash)
        {
            if (Cache.TryGetValue(hash, out CacheEntry? existing))
            {
                return Task.FromResult(existing.Info);
            }

            if (InFlightMeta.TryGetValue(hash, out Task<BeatSaverMapInfo?>? pending))
            {
                return pending;
            }

            Task<BeatSaverMapInfo?> task = FetchMetadataCoreAsync(hash);
            InFlightMeta[hash] = task;
            return task;
        }

        private static async Task<BeatSaverMapInfo?> FetchMetadataCoreAsync(string hash)
        {
            try
            {
                BeatSaverMapInfo? info = await DownloadMetadataAsync(hash);
                CacheEntry entry = GetOrCreateEntry(hash);
                entry.Info = info;
                if (info != null && entry.Sprite != null)
                {
                    info.CoverSprite = entry.Sprite;
                }

                return info;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                InFlightMeta.Remove(hash);
            }
        }

        private static async Task<Sprite?> FetchAndDecodeCoverAsync(string hash)
        {
            try
            {
                BeatSaverMapInfo? info = await FetchMetadataAsync(hash);
                string? coverUrl = info?.CoverUrl;
                if (string.IsNullOrEmpty(coverUrl))
                {
                    MarkCover(hash, null, null);
                    return null;
                }

                byte[]? bytes = await DownloadImageBytesAsync(coverUrl!);
                if (bytes == null || bytes.Length == 0)
                {
                    MarkCover(hash, null, null);
                    return null;
                }

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, bytes, markNonReadable: true))
                {
                    UnityEngine.Object.Destroy(tex);
                    MarkCover(hash, null, null);
                    return null;
                }

                Sprite sprite = Sprite.Create(
                    tex,
                    new Rect(0f, 0f, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f),
                    100f);
                MarkCover(hash, tex, sprite);
                return sprite;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                InFlightCover.Remove(hash);
            }
        }

        private static async Task<BeatSaverMapInfo?> DownloadMetadataAsync(string hash)
        {
            using HttpResponseMessage metaResponse = await Http
                .GetAsync($"{ApiBaseUrl}/maps/hash/{hash.ToLowerInvariant()}")
                .ConfigureAwait(false);
            if (!metaResponse.IsSuccessStatusCode)
            {
                return null;
            }

            string json = await metaResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
            JObject map = JObject.Parse(json);
            JToken? meta = map["metadata"];
            JToken? version = map["versions"]?.FirstOrDefault(v =>
                string.Equals(v.Value<string>("hash"), hash, StringComparison.OrdinalIgnoreCase))
                ?? map["versions"]?.FirstOrDefault();

            var info = new BeatSaverMapInfo
            {
                Hash = hash,
                SongName = meta?.Value<string>("songName") ?? string.Empty,
                SongAuthor = meta?.Value<string>("songAuthorName") ?? string.Empty,
                Mapper = meta?.Value<string>("levelAuthorName") ?? string.Empty,
                Bpm = meta?.Value<float?>("bpm") ?? 0f,
                DurationSec = meta?.Value<float?>("duration") ?? 0f,
                BlRanked = map.Value<bool?>("blRanked") ?? false,
                SsRanked = map.Value<bool?>("ranked") ?? false,
                CoverUrl = version?.Value<string>("coverURL"),
            };

            if (version?["diffs"] is JArray diffs)
            {
                foreach (JToken d in diffs)
                {
                    if (!TryParseDifficulty(d.Value<string>("difficulty"), out Difficulty diff))
                    {
                        continue;
                    }

                    var diffInfo = new BeatSaverDiffInfo
                    {
                        Characteristic = d.Value<string>("characteristic") ?? "Standard",
                        Difficulty = diff,
                        Njs = d.Value<float?>("njs") ?? 0f,
                        Nps = d.Value<float?>("nps") ?? 0f,
                        Notes = d.Value<int?>("notes") ?? 0,
                        Bombs = d.Value<int?>("bombs") ?? 0,
                        Obstacles = d.Value<int?>("obstacles") ?? 0,
                        BlStars = ParsePositiveFloat(d["blStars"]),
                        SsStars = ParsePositiveFloat(d["stars"]),
                    };

                    if (d.Value<bool?>("ne") == true) diffInfo.Requirements.Add("Noodle Extensions");
                    if (d.Value<bool?>("me") == true) diffInfo.Requirements.Add("Mapping Extensions");
                    if (d.Value<bool?>("chroma") == true) diffInfo.Requirements.Add("Chroma");
                    if (d.Value<bool?>("cinema") == true) diffInfo.Requirements.Add("Cinema");
                    info.Diffs.Add(diffInfo);
                }
            }

            return info;
        }

        private static float? ParsePositiveFloat(JToken? token)
        {
            if (token == null || token.Type == JTokenType.Null)
            {
                return null;
            }

            float val = token.Value<float>();
            return val > 0.001f ? val : (float?)null;
        }

        private static bool TryParseDifficulty(string? name, out Difficulty difficulty)
        {
            switch (name?.Trim())
            {
                case "Easy":
                    difficulty = Difficulty.Easy;
                    return true;
                case "Normal":
                    difficulty = Difficulty.Normal;
                    return true;
                case "Hard":
                    difficulty = Difficulty.Hard;
                    return true;
                case "Expert":
                    difficulty = Difficulty.Expert;
                    return true;
                case "ExpertPlus":
                    difficulty = Difficulty.ExpertPlus;
                    return true;
                default:
                    difficulty = Difficulty.ExpertPlus;
                    return false;
            }
        }

        private static async Task<byte[]?> DownloadImageBytesAsync(string coverUrl)
        {
            using HttpResponseMessage imgResponse = await Http
                .GetAsync(coverUrl, HttpCompletionOption.ResponseHeadersRead)
                .ConfigureAwait(false);
            if (!imgResponse.IsSuccessStatusCode)
            {
                return null;
            }

            if (imgResponse.Content.Headers.ContentLength is long len && len > MaxCoverBytes)
            {
                return null;
            }

            byte[] data = await imgResponse.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            return data.Length <= MaxCoverBytes ? data : null;
        }

        private static CacheEntry GetOrCreateEntry(string hash)
        {
            if (Cache.TryGetValue(hash, out CacheEntry? existing))
            {
                return existing;
            }

            while (Cache.Count >= MaxEntries && Order.Count > 0)
            {
                string oldest = Order.Dequeue();
                if (Cache.TryGetValue(oldest, out CacheEntry? evicted))
                {
                    if (evicted.Sprite != null)
                    {
                        UnityEngine.Object.Destroy(evicted.Sprite);
                    }

                    if (evicted.Texture != null)
                    {
                        UnityEngine.Object.Destroy(evicted.Texture);
                    }

                    Cache.Remove(oldest);
                }
            }

            var created = new CacheEntry();
            Cache[hash] = created;
            Order.Enqueue(hash);
            return created;
        }

        private static void MarkCover(string hash, Texture2D? tex, Sprite? sprite)
        {
            CacheEntry entry = GetOrCreateEntry(hash);
            entry.Texture = tex;
            entry.Sprite = sprite;
            entry.CoverAttempted = true;
            if (entry.Info != null)
            {
                entry.Info.CoverSprite = sprite;
            }
        }

        private static string? ExtractHash(string levelId)
        {
            if (string.IsNullOrEmpty(levelId))
            {
                return null;
            }

            return new LevelRef { LevelId = levelId }.CustomLevelHash;
        }
    }
}
