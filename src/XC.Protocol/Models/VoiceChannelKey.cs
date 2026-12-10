#nullable enable
using System;
using System.Security.Cryptography;
using System.Text;

namespace XC.Protocol.Models
{
    /// <summary>
    /// Derives opaque 32-byte SHA-256 voice channel keys from either a user-chosen
    /// lobby code (global always-on voice) or a server-issued multiplayer room token.
    /// </summary>
    /// <remarks>
    /// Hashing the lobby code client-side ensures the server never sees or logs the
    /// plaintext code and keeps lobby-code channels strictly separated from room tokens.
    /// </remarks>
    public static class VoiceChannelKey
    {
        /// <summary>Exact length of a SHA-256 voice channel key in bytes.</summary>
        public const int KeyLengthBytes = 32;

        /// <summary>Minimum length of a user-entered voice lobby code.</summary>
        public const int MinCodeLength = 4;

        /// <summary>Maximum length of a user-entered voice lobby code.</summary>
        public const int MaxCodeLength = 32;

        private const string LobbyCodeDomain = "xc-voice-v1:";
        private const string RoomTokenDomain = "xc-voice-room-v1:";

        /// <summary>Derives a 32-byte channel key from a user-entered lobby code (case-insensitive, trimmed).</summary>
        public static byte[] FromLobbyCode(string code)
        {
            if (!TryFromLobbyCode(code, out byte[] key))
            {
                throw new ArgumentException($"Voice lobby code must be {MinCodeLength}-{MaxCodeLength} characters.", nameof(code));
            }

            return key;
        }

        /// <summary>Tries to derive a 32-byte channel key from a user-entered lobby code.</summary>
        public static bool TryFromLobbyCode(string? code, out byte[] key)
        {
            string normalized = (code ?? string.Empty).Trim().ToLowerInvariant();
            if (normalized.Length < MinCodeLength || normalized.Length > MaxCodeLength)
            {
                key = Array.Empty<byte>();
                return false;
            }

            key = Hash(LobbyCodeDomain + normalized);
            return true;
        }

        /// <summary>Derives a 32-byte channel key from a server-issued multiplayer room voice token.</summary>
        public static byte[] FromRoomToken(string token)
        {
            string normalized = (token ?? string.Empty).Trim();
            if (normalized.Length == 0)
            {
                throw new ArgumentException("Voice room token cannot be empty.", nameof(token));
            }

            return Hash(RoomTokenDomain + normalized);
        }

        /// <summary>True if <paramref name="key"/> is a valid 32-byte channel key.</summary>
        public static bool IsValid(byte[]? key) => key != null && key.Length == KeyLengthBytes;

        /// <summary>Upper-case hex string suitable as a dictionary key on the server.</summary>
        public static string ToHex(byte[] key)
        {
            if (!IsValid(key))
            {
                throw new ArgumentException("Invalid voice channel key.", nameof(key));
            }

            return BitConverter.ToString(key).Replace("-", string.Empty);
        }

        private static byte[] Hash(string input)
        {
            using SHA256 sha = SHA256.Create();
            return sha.ComputeHash(Encoding.UTF8.GetBytes(input));
        }
    }
}
