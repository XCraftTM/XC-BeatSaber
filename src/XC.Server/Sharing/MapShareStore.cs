#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace XC.Server.Sharing
{
    /// <summary>
    /// Maps that are not on BeatSaver, passed from one player to the others through the
    /// server: one-time upload tokens, size limits and a short lifetime. Not thread-safe
    /// (used under the hub lock). The server never opens the archives; clients check them.
    /// </summary>
    internal sealed class MapShareStore
    {
        private readonly Dictionary<string, (byte[] Data, long ExpiresMs)> _maps = new Dictionary<string, (byte[], long)>();
        private readonly Dictionary<string, PendingUpload> _uploads = new Dictionary<string, PendingUpload>();
        private readonly long _maxMapBytes;
        private readonly long _maxTotalBytes;
        private readonly long _lifetimeMs;
        private readonly long _uploadTimeoutMs;

        public MapShareStore(long maxMapBytes, long maxTotalBytes, long lifetimeMs, long uploadTimeoutMs)
        {
            _maxMapBytes = maxMapBytes;
            _maxTotalBytes = maxTotalBytes;
            _lifetimeMs = lifetimeMs;
            _uploadTimeoutMs = uploadTimeoutMs;
        }

        /// <summary>Largest accepted archive in bytes.</summary>
        public long MaxMapBytes => _maxMapBytes;

        /// <summary>True if a SongCore hash looks valid (40 hex characters).</summary>
        public static bool IsValidHash(string hash) => hash.Length == 40 && hash.All(Uri.IsHexDigit);

        public bool Has(string hash) => _maps.ContainsKey(hash);

        public byte[]? Get(string hash, long nowMs) => _maps.TryGetValue(hash, out var map) && map.ExpiresMs > nowMs ? map.Data : null;

        /// <summary>True if an upload for <paramref name="hash"/> is already requested.</summary>
        public bool IsUploadPending(string hash) => _uploads.ContainsKey(hash);

        /// <summary>Remembers a waiting player; returns false if they were already waiting.</summary>
        public void AddWaiting(string hash, int playerId)
        {
            if (_uploads.TryGetValue(hash, out PendingUpload? pending))
            {
                pending.Waiting.Add(playerId);
            }
        }

        /// <summary>Starts an upload request and returns its one-time token.</summary>
        public string RequestUpload(string hash, int uploaderId, int firstWaiting, long nowMs)
        {
            string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var pending = new PendingUpload(token, uploaderId, nowMs + _uploadTimeoutMs);
            pending.Waiting.Add(firstWaiting);
            _uploads[hash] = pending;
            return token;
        }

        /// <summary>
        /// Stores an upload if the token matches. Returns the waiting players, or null if the
        /// token is wrong/expired or the archive too large.
        /// </summary>
        public IReadOnlyCollection<int>? Complete(string hash, string token, byte[] data, long nowMs)
        {
            if (!_uploads.TryGetValue(hash, out PendingUpload? pending) || pending.Token != token || pending.ExpiresMs < nowMs
                || data.Length == 0 || data.Length > _maxMapBytes)
            {
                return null;
            }

            _uploads.Remove(hash);
            MakeRoom(data.Length);
            _maps[hash] = (data, nowMs + _lifetimeMs);
            return pending.Waiting;
        }

        /// <summary>Drops expired maps; returns the players of timed-out uploads per hash.</summary>
        public List<(string Hash, IReadOnlyCollection<int> Waiting)> Expire(long nowMs)
        {
            foreach (string hash in _maps.Where(m => m.Value.ExpiresMs <= nowMs).Select(m => m.Key).ToList())
            {
                _maps.Remove(hash);
            }

            var failed = new List<(string, IReadOnlyCollection<int>)>();
            foreach (var upload in _uploads.Where(u => u.Value.ExpiresMs <= nowMs).ToList())
            {
                _uploads.Remove(upload.Key);
                failed.Add((upload.Key, upload.Value.Waiting));
            }

            return failed;
        }

        private void MakeRoom(long bytes)
        {
            // Oldest-expiring first until the new map fits into the total budget.
            while (_maps.Count > 0 && _maps.Values.Sum(m => (long)m.Data.Length) + bytes > _maxTotalBytes)
            {
                _maps.Remove(_maps.OrderBy(m => m.Value.ExpiresMs).First().Key);
            }
        }

        private sealed class PendingUpload
        {
            public PendingUpload(string token, int uploaderId, long expiresMs)
            {
                Token = token;
                UploaderId = uploaderId;
                ExpiresMs = expiresMs;
            }

            public string Token { get; }

            public int UploaderId { get; }

            public long ExpiresMs { get; }

            public HashSet<int> Waiting { get; } = new HashSet<int>();
        }
    }
}
