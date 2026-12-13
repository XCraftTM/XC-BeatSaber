#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace XC.Voice.Audio
{
    /// <summary>
    /// Owns one persistent <see cref="VoiceSpeaker"/> per remote peer across scene changes.
    /// Main-thread only.
    /// </summary>
    internal sealed class VoiceSpeakerBank : IDisposable
    {
        private readonly Dictionary<int, VoiceSpeaker> _speakers = new Dictionary<int, VoiceSpeaker>();
        private GameObject? _root;

        public void PushAudio(int peerId, ushort sequence, byte[] opusFrame, float gain)
        {
            VoiceSpeaker speaker = GetOrCreate(peerId, gain);
            speaker.Gain = gain;
            int active = gain > 0f ? 1 : 0;
            foreach (var other in _speakers.Values)
            {
                if (other != null && other != speaker && other.IsSpeaking && other.Gain > 0f) active++;
            }
            foreach (var other in _speakers.Values)
            {
                if (other != null) other.SetMixSize(active);
            }
            speaker.EnqueuePacket(sequence, opusFrame);
        }

        public bool IsPeerSpeaking(int peerId) =>
            _speakers.TryGetValue(peerId, out VoiceSpeaker? speaker) && speaker != null && speaker.IsSpeaking;

        /// <summary>Use the strongest current speaker without scanning every stream for echo.</summary>
        public PlaybackReference? LoudestReference()
        {
            VoiceSpeaker? best = null;
            foreach (var speaker in _speakers.Values)
            {
                if (speaker != null && speaker.IsSpeaking && speaker.Gain > 0f
                    && (best == null || speaker.ReferencePower > best.ReferencePower))
                {
                    best = speaker;
                }
            }

            return best?.Reference;
        }

        public void SetPeerGain(int peerId, float gain)
        {
            if (_speakers.TryGetValue(peerId, out VoiceSpeaker? speaker) && speaker != null)
            {
                speaker.Gain = gain;
            }
        }

        public void UpdateAllGains(Func<int, float> gainForPeer)
        {
            foreach (KeyValuePair<int, VoiceSpeaker> entry in _speakers)
            {
                if (entry.Value != null)
                {
                    entry.Value.Gain = gainForPeer(entry.Key);
                }
            }
        }

        public void RemovePeer(int peerId)
        {
            if (_speakers.TryGetValue(peerId, out VoiceSpeaker? speaker))
            {
                _speakers.Remove(peerId);
                if (speaker != null)
                {
                    UnityEngine.Object.Destroy(speaker.gameObject);
                }
            }
        }

        public void Clear()
        {
            foreach (VoiceSpeaker speaker in _speakers.Values)
            {
                if (speaker != null)
                {
                    UnityEngine.Object.Destroy(speaker.gameObject);
                }
            }

            _speakers.Clear();
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
        }

        public void Dispose() => Clear();

        private VoiceSpeaker GetOrCreate(int peerId, float initialGain)
        {
            if (_speakers.TryGetValue(peerId, out VoiceSpeaker? existing) && existing != null)
            {
                return existing;
            }

            if (_root == null)
            {
                _root = new GameObject("XC.Voice.Audio");
                UnityEngine.Object.DontDestroyOnLoad(_root);
            }

            var child = new GameObject($"XC.Voice.Peer_{peerId}");
            child.transform.SetParent(_root.transform, false);
            VoiceSpeaker speaker = child.AddComponent<VoiceSpeaker>();
            speaker.InitializePlayback(initialGain);
            _speakers[peerId] = speaker;
            return speaker;
        }
    }
}
