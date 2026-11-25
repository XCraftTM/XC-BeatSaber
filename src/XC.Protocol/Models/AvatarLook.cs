#nullable enable
using System.Collections.Generic;
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>
    /// How a player's avatar looks, as opaque data of the game's avatar systems
    /// (per system: type hash + bytes). XC only relays it; the client adapter decodes it.
    /// </summary>
    public sealed class AvatarLook
    {
        /// <summary>Maximum number of avatar systems in one look.</summary>
        public const int MaxEntries = 4;

        /// <summary>Maximum data per system (the game's BeatAvatar data is a few hundred bytes).</summary>
        public const int MaxEntryBytes = 1024;

        /// <summary>Encoded size upper bound in bytes.</summary>
        public const int MaxSizeBytes = 2 + MaxEntries * (4 + 2 + MaxEntryBytes);

        /// <summary>Entries: avatar system type hash and its data.</summary>
        public List<(uint TypeHash, byte[] Data)> Entries { get; } = new List<(uint, byte[])>();

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteCount(Entries.Count, MaxEntries);
            foreach ((uint hash, byte[] data) in Entries)
            {
                writer.WriteUInt(hash);
                writer.WriteBytes(data, MaxEntryBytes);
            }
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static AvatarLook Read(XcReader reader)
        {
            var look = new AvatarLook();
            int count = reader.ReadCount(MaxEntries);
            for (int i = 0; i < count; i++)
            {
                look.Entries.Add((reader.ReadUInt(), reader.ReadBytes(MaxEntryBytes)));
            }

            return look;
        }
    }
}
