#nullable enable
using System.Collections.Generic;
using System.Linq;
using XC.Protocol.Packets;
using XC.Protocol.Packets.Voice;
using XC.Server.Hub;

namespace XC.Server.Voice
{
    /// <summary>
    /// One voice channel (SFU relay). Does not decode or mix audio; forwards Opus frames
    /// from one peer to all other peers in the same channel.
    /// </summary>
    internal sealed class VoiceChannel
    {
        private readonly List<VoiceMember> _members = new List<VoiceMember>();

        public VoiceChannel(string channelHex)
        {
            ChannelHex = channelHex;
        }

        public string ChannelHex { get; }

        public int Count => _members.Count;

        public bool IsEmpty => _members.Count == 0;

        public IReadOnlyList<VoiceMember> Members => _members;

        public VoiceMember? Find(int peerId) => _members.FirstOrDefault(m => m.PeerId == peerId);

        public void Add(VoiceMember member, IPacketSink sink)
        {
            _members.Add(member);

            var state = new VoiceChannelStatePacket();
            foreach (VoiceMember existing in _members)
            {
                state.Peers.Add(existing.ToVoicePeer());
            }

            sink.Send(member.PeerId, state);
            Broadcast(new VoicePeerJoinedPacket { Peer = member.ToVoicePeer() }, sink, exceptPeerId: member.PeerId);
        }

        public bool Remove(int peerId, IPacketSink sink)
        {
            VoiceMember? member = Find(peerId);
            if (member == null)
            {
                return false;
            }

            _members.Remove(member);
            Broadcast(new VoicePeerLeftPacket { PeerId = peerId }, sink);
            return true;
        }

        public bool SetMute(int peerId, bool isMuted, IPacketSink sink)
        {
            VoiceMember? member = Find(peerId);
            if (member == null)
            {
                return false;
            }

            if (member.IsMuted == isMuted)
            {
                return true;
            }

            member.IsMuted = isMuted;
            Broadcast(new VoiceMuteStatePacket { PeerId = peerId, IsMuted = isMuted }, sink, exceptPeerId: peerId);
            return true;
        }

        public void RelayAudio(int senderId, ushort sequence, byte[] opusFrame, IPacketSink sink)
        {
            if (_members.Count <= 1)
            {
                return;
            }

            var packet = new VoiceAudioPacket
            {
                SenderId = senderId,
                Sequence = sequence,
                OpusFrame = opusFrame,
            };
            Broadcast(packet, sink, exceptPeerId: senderId);
        }

        private void Broadcast(IXcPacket packet, IPacketSink sink, int exceptPeerId = 0)
        {
            for (int i = 0; i < _members.Count; i++)
            {
                int id = _members[i].PeerId;
                if (id != exceptPeerId)
                {
                    sink.Send(id, packet);
                }
            }
        }
    }
}
