#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets
{
    /// <summary>
    /// A message exchanged between client and server.
    /// </summary>
    /// <remarks>
    /// Rules (AGENTS.md §5.6): new fields are only appended, <see cref="Version"/>
    /// is bumped, and <see cref="Read"/> accepts every older version. Readers ignore
    /// trailing bytes, so older peers can read newer packets too.
    /// </remarks>
    public interface IXcPacket
    {
        /// <summary>Wire id. See <see cref="PacketId"/>.</summary>
        PacketId Id { get; }

        /// <summary>Layout version written by this build (starts at 1).</summary>
        byte Version { get; }

        /// <summary>Transport channel this packet must be sent on.</summary>
        DeliveryChannel Channel { get; }

        /// <summary>Writes the payload (without frame header).</summary>
        void Write(XcWriter writer);

        /// <summary>Reads the payload written with layout <paramref name="version"/>.</summary>
        void Read(XcReader reader, byte version);
    }
}
