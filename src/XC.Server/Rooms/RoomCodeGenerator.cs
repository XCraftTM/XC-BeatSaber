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

        /// <summary>Creates a code like "K7QXM" from <see cref="ProtocolInfo.RoomCodeAlphabet"/>.</summary>
        public static string CreateRoomCode()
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
