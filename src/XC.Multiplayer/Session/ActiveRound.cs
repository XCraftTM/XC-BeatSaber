#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;

namespace XC.Multiplayer.Session
{
    /// <summary>The round the local player takes part in (from LoadLevel until Results).</summary>
    internal sealed class ActiveRound
    {
        internal ActiveRound(LevelSelection selection, IReadOnlyList<int> participants, bool allowScoreSubmission)
        {
            Selection = selection;
            Participants = participants;
            AllowScoreSubmission = allowScoreSubmission;
        }

        public LevelSelection Selection { get; }

        public IReadOnlyList<int> Participants { get; internal set; }

        public bool AllowScoreSubmission { get; }

        /// <summary>Server time at which song time 0 plays; null until LevelStart arrived.</summary>
        public long? StartTimeServerMs { get; internal set; }

        /// <summary>
        /// True if the local player only watches (#3): not a participant on the server,
        /// no own notes, sabers or score.
        /// </summary>
        public bool IsSpectating { get; internal set; }

        /// <summary>Player being watched while spectating.</summary>
        public int SpectateTargetId { get; internal set; }

        /// <summary>
        /// Song position (seconds) the local level starts at: 0 normally, later when
        /// joining mid-song (#6). The song is released at StartTime + this offset.
        /// </summary>
        public float JoinOffsetSec { get; internal set; }

        /// <summary>Last live score of the local player (used for accuracy in the result).</summary>
        public ScoreSnapshot? LastScore { get; internal set; }

        /// <summary>True once the local result was sent (avoids sending twice).</summary>
        public bool ResultSent { get; internal set; }
    }
}
