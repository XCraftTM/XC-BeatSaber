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
    /// <summary>
    /// Lightweight, bounded in-memory BeatSaver cover preview cache for custom maps that are not
    /// installed locally yet. Fetches only the ~2 KB map metadata + ~20-40 KB JPEG cover so both
    /// SongCard and native LevelBar display real artwork immediately without downloading the map ZIP.
    /// </summary>
    internal static class BeatSaverCoverCache
    {
        private const string ApiBaseUrl = "https://api.beatsaver.com";
        private const int TimeoutSec = 10;
        private const int MaxCoverBytes = 2 * 1024 * 1024;
        private const int MaxEntries = 24;

        private static readonly HttpClient Http = CreateClient();
        private static readonly Dictionary<string, CacheEntry> Cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<string> Order = new Queue<string>();
        private static readonly Dictionary<string, Task<Sprite?>> InFlight = new Dictionary<string, Task<Sprite?>>(StringComparer.OrdinalIgnoreCase);

        private sealed class CacheEntry
        {
            public Texture2D? Texture;
            public Sprite? Sprite;
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(TimeoutSec) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("XC-BeatSaber/0.1");
            return client;
        }

        /// <summary>Synchronous cache check (Unity main thread).</summary>
        public static bool TryGetCached(string levelId, out Sprite? sprite)
        {
            sprite = null;
            string? hash = ExtractHash(levelId);
            if (hash == null || !Cache.TryGetValue(hash, out CacheEntry? entry))
            {
                return false;
            }

            if (entry.Sprite == null)
            {
                return true;
            }

            sprite = entry.Sprite;
            return true;
        }

        /// <summary>
        /// Fetches and caches the BeatSaver cover Sprite for a custom level id (must be called on
        /// the Unity main thread so the SynchronizationContext resumes on the main thread for texture decode).
        /// </summary>
        public static Task<Sprite?> GetCoverSpriteAsync(string levelId)
        {
            string? hash = ExtractHash(levelId);
            if (hash == null)
            {
                return Task.FromResult<Sprite?>(null);
            }

            if (Cache.TryGetValue(hash, out CacheEntry? existing))
            {
                return Task.FromResult(existing.Sprite);
            }

            if (InFlight.TryGetValue(hash, out Task<Sprite?>? pending))
            {
                return pending;
            }

            Task<Sprite?> task = FetchAndDecodeAsync(hash);
            InFlight[hash] = task;
            return task;
        }

        private static async Task<Sprite?> FetchAndDecodeAsync(string hash)
        {
            try
            {
                // Intentionally keep the caller's Unity SynchronizationContext (no ConfigureAwait(false)
                // here) so Texture2D / ImageConversion / Sprite.Create and dictionary updates run safely
                // on the Unity main thread while all HTTP I/O stays off-thread inside DownloadCoverBytesAsync.
                byte[]? bytes = await DownloadCoverBytesAsync(hash);
                if (bytes == null || bytes.Length == 0)
                {
                    Store(hash, null, null);
                    return null;
                }

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, bytes, markNonReadable: true))
                {
                    UnityEngine.Object.Destroy(tex);
                    Store(hash, null, null);
                    return null;
                }

                Sprite sprite = Sprite.Create(
                    tex,
                    new Rect(0f, 0f, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f),
                    100f);
                Store(hash, tex, sprite);
                return sprite;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                InFlight.Remove(hash);
            }
        }

        private static async Task<byte[]?> DownloadCoverBytesAsync(string hash)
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
            JToken? version = map["versions"]?.FirstOrDefault(v =>
                string.Equals(v.Value<string>("hash"), hash, StringComparison.OrdinalIgnoreCase))
                ?? map["versions"]?.FirstOrDefault();
            string? coverUrl = version?.Value<string>("coverURL");
            if (string.IsNullOrEmpty(coverUrl))
            {
                return null;
            }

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

        private static void Store(string hash, Texture2D? tex, Sprite? sprite)
        {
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

            Cache[hash] = new CacheEntry { Texture = tex, Sprite = sprite };
            Order.Enqueue(hash);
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
