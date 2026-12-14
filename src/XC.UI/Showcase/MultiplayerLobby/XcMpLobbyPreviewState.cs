#nullable enable
using System;
using XC.UI.Core;

namespace XC.UI.Showcase.MultiplayerLobby
{
    /// <summary>
    /// Shared reactive state connecting Left, Center, and Right screens of the
    /// Multiplayer+-inspired 3-screen XC Multiplayer Lobby UI preview.
    /// </summary>
    public sealed class XcMpLobbyPreviewState
    {
        /// <summary>Simulated role: Host (editable room controls) vs Guest (host controls locked).</summary>
        public XcState<bool> IsHost { get; } = new XcState<bool>(true);

        /// <summary>Whether the room is listed in the public server browser.</summary>
        public XcState<bool> IsPublic { get; } = new XcState<bool>(true);

        /// <summary>Whether the room code is masked as <c>•••••</c> for streamers.</summary>
        public XcState<bool> CodeHidden { get; } = new XcState<bool>(false);

        /// <summary>Local player ready state.</summary>
        public XcState<bool> IsReady { get; } = new XcState<bool>(true);

        /// <summary>Local player spectating toggle.</summary>
        public XcState<bool> IsSpectating { get; } = new XcState<bool>(false);

        /// <summary>Leaderboard upload enabled (ON by default).</summary>
        public XcState<bool> LeaderboardUpload { get; } = new XcState<bool>(true);

        /// <summary>Personal arena view preference (0 = Front [default], 1 = Lanes, 2 = Gallery). Editable by every player.</summary>
        public XcState<int> LayoutIndex { get; } = new XcState<int>(0);

        /// <summary>Song choice mode (0 = Host, 1 = Vote, 2 = Queue, 3 = Random).</summary>
        public XcState<int> SongPickIndex { get; } = new XcState<int>(0);

        /// <summary>Own difficulty per player.</summary>
        public XcState<bool> FreeDiff { get; } = new XcState<bool>(true);

        /// <summary>Own modifiers per player.</summary>
        public XcState<bool> FreeMods { get; } = new XcState<bool>(true);

        /// <summary>Countdown seconds before round start.</summary>
        public XcState<float> CountdownSeconds { get; } = new XcState<float>(5f);

        /// <summary>Skip post-round results screen.</summary>
        public XcState<bool> SkipResults { get; } = new XcState<bool>(false);

        /// <summary>Max wait seconds for slower finishers.</summary>
        public XcState<float> ResultsWaitSeconds { get; } = new XcState<float>(15f);

        /// <summary>Comma-separated blocked mod IDs.</summary>
        public XcState<string> BlockedMods { get; } = new XcState<string>(string.Empty);

        /// <summary>Local voice chat microphone muted state.</summary>
        public XcState<bool> VoiceMuted { get; } = new XcState<bool>(false);

        /// <summary>Toggles Center Stage between Beatmap Stage (false) and full Room Settings (true).</summary>
        public XcState<bool> ShowRoomSettings { get; } = new XcState<bool>(false);

        /// <summary>Right-Screen table tab (0 = Lobby Roster, 1 = Last Results).</summary>
        public XcState<int> RightTableTab { get; } = new XcState<int>(0);

        /// <summary>Active selected beatmap title.</summary>
        public XcState<string> SongTitle { get; } = new XcState<string>("As The World Caves In");

        /// <summary>Active selected beatmap artist / mapper subtitle.</summary>
        public XcState<string> SongAuthor { get; } = new XcState<string>("Matt Maltese · Mapped by Mawntee & Fatalution");

        /// <summary>Active selected beatmap BPM display.</summary>
        public XcState<string> SongBpm { get; } = new XcState<string>("184");

        /// <summary>Active selected beatmap length display.</summary>
        public XcState<string> SongLength { get; } = new XcState<string>("3:28");

        /// <summary>Active selected beatmap NPS display.</summary>
        public XcState<string> SongNps { get; } = new XcState<string>("7.4");

        /// <summary>Active selected beatmap note count display.</summary>
        public XcState<string> SongNotes { get; } = new XcState<string>("1,482");

        /// <summary>Active selected beatmap bomb count display.</summary>
        public XcState<string> SongBombs { get; } = new XcState<string>("24");

        /// <summary>Active selected beatmap obstacle/wall count display.</summary>
        public XcState<string> SongWalls { get; } = new XcState<string>("18");

        /// <summary>Active selected beatmap Note Jump Speed (NJS).</summary>
        public XcState<string> SongNjs { get; } = new XcState<string>("20");

        /// <summary>BeatLeader ranked star rating (empty = unranked on BL).</summary>
        public XcState<string> BlStars { get; } = new XcState<string>("9.42");

        /// <summary>ScoreSaber ranked star rating (empty = unranked on SS).</summary>
        public XcState<string> SsStars { get; } = new XcState<string>("8.85");

        /// <summary>Optional requirement warning (e.g. missing NoodleExtensions / Chroma).</summary>
        public XcState<string> RequirementWarning { get; } = new XcState<string>(string.Empty);

        /// <summary>Selected difficulty tab index (0..4).</summary>
        public XcState<int> SelectedDiffIndex { get; } = new XcState<int>(4);

        /// <summary>Own suggested song (empty = no personal suggestion).</summary>
        public XcState<string> OwnSuggestion { get; } = new XcState<string>(string.Empty);

        /// <summary>Whether a simulated map download bar is currently visible.</summary>
        public XcState<bool> IsDownloading { get; } = new XcState<bool>(false);

        /// <summary>Simulated map download progress (0..1).</summary>
        public XcState<float> DownloadProgress { get; } = new XcState<float>(0.68f);

        /// <summary>Status line shown in the bottom bar.</summary>
        public XcState<string> StatusMessage { get; } = new XcState<string>("All 7 players ready - Press START");

        /// <summary>Applies a picked song from the Right Screen player list or SongCore selector.</summary>
        public void SelectSong(
            string title,
            string author,
            string bpm,
            string length,
            string nps,
            string notes,
            int diffIndex,
            string njs = "20",
            string blStars = "",
            string ssStars = "",
            string reqWarning = "")
        {
            SongTitle.Value = title;
            SongAuthor.Value = author;
            SongBpm.Value = bpm;
            SongLength.Value = length;
            SongNps.Value = nps;
            SongNotes.Value = notes;
            SongNjs.Value = njs;
            BlStars.Value = blStars;
            SsStars.Value = ssStars;
            RequirementWarning.Value = reqWarning;
            SelectedDiffIndex.Value = diffIndex;
            ShowRoomSettings.Value = false;
            StatusMessage.Value = !string.IsNullOrEmpty(reqWarning)
                ? $"Warning: {reqWarning}"
                : (IsHost.Value
                    ? $"Selected {title} - Ready to start"
                    : $"Suggested {title} to lobby");
        }
    }
}
