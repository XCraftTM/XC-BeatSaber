#nullable enable
using System;
using System.Security.Cryptography;
using XC.Protocol;

namespace XC.Server.Rooms
{
    /// <summary>Creates random room codes and host keys.</summary>
    internal static class RoomCodeGenerator
    {
        private const int HostKeyBytes = 24;

        // Codes are read aloud and shown on streams, so a few offensive letter groups are
        // never generated (idea from BeatUpRcelyte's code pool). The alphabet has no I/O,
        // which already rules out most words.
        private static readonly string[] BlockedParts = { "FUCK", "FUK", "FCK", "CUNT", "FAG", "SEX", "ASS", "KKK", "NGR", "88" };

        /// <summary>Creates a code like "K7QXM" from <see cref="ProtocolInfo.RoomCodeAlphabet"/>.</summary>
        public static string CreateRoomCode()
        {
            string code;
            do
            {
                code = RandomCode();
            }
            while (IsBlocked(code));

            return code;
        }

        /// <summary>True if the code contains a blocked letter group.</summary>
        public static bool IsBlocked(string code)
        {
            foreach (string part in BlockedParts)
            {
                if (code.IndexOf(part, StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static string RandomCode()
        {
            // Cryptographic randomness so codes cannot be predicted from earlier ones.
            var chars = new char[ProtocolInfo.RoomCodeLength];
            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = ProtocolInfo.RoomCodeAlphabet[RandomNumberGenerator.GetInt32(ProtocolInfo.RoomCodeAlphabet.Length)];
            }

            return new string(chars);
        }

        /// <summary>Creates a URL-safe secret that grants host rights.</summary>
        public static string CreateHostKey()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(HostKeyBytes);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
