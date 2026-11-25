#nullable enable
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;

namespace XC.Server.Hub
{
    /// <summary>
    /// Outgoing side of the transport. Game logic only talks to this interface,
    /// which keeps it testable without sockets.
    /// </summary>
    public interface IPacketSink
    {
        /// <summary>Sends a packet to one session on the packet's own channel.</summary>
        void Send(int sessionId, IXcPacket packet);

        /// <summary>Closes a session; <paramref name="reason"/> is delivered with the disconnect.</summary>
        void Disconnect(int sessionId, ErrorPacket reason);

        /// <summary>Round-trip time of the session in milliseconds, or null if unknown.</summary>
        int? GetRoundTripMs(int sessionId);
    }
}
