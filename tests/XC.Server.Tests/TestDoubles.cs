#nullable enable
using System.Collections.Generic;
using System.Linq;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Connection;
using XC.Server.Hub;
using XC.Server.Time;

namespace XC.Server.Tests
{
    /// <summary>Clock under test control.</summary>
    internal sealed class FakeClock : IServerClock
    {
        public long NowMs { get; set; } = 1_000_000;

        public void Advance(long ms) => NowMs += ms;
    }

    /// <summary>Records everything the hub sends.</summary>
    internal sealed class RecordingSink : IPacketSink
    {
        public List<(int SessionId, IXcPacket Packet)> Sent { get; } = new List<(int, IXcPacket)>();

        public List<(int SessionId, ErrorPacket Reason)> Disconnects { get; } = new List<(int, ErrorPacket)>();

        private readonly PacketSerializer _wire = new PacketSerializer();

        public void Send(int sessionId, IXcPacket packet) =>
            Sent.Add((sessionId, _wire.Decode(_wire.Encode(packet))));

        public void Disconnect(int sessionId, ErrorPacket reason) => Disconnects.Add((sessionId, reason));

        public Dictionary<int, int> RoundTrips { get; } = new Dictionary<int, int>();

        public int? GetRoundTripMs(int sessionId) => RoundTrips.TryGetValue(sessionId, out int ms) ? ms : (int?)null;

        public IEnumerable<T> To<T>(int sessionId) where T : IXcPacket =>
            Sent.Where(s => s.SessionId == sessionId).Select(s => s.Packet).OfType<T>();

        public T LastTo<T>(int sessionId) where T : IXcPacket => To<T>(sessionId).Last();

        public void Clear() => Sent.Clear();
    }
}
