#nullable enable
using System;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Local view choices of the lobby that several controls share: whether the room code is
    /// shown (tab button and eye icon in the title bar) and what the right screen shows.
    /// </summary>
    /// <remarks>Not sent to the server; every player decides for himself (e.g. streamers hide the code).</remarks>
    internal sealed class LobbyViewState
    {
        /// <summary>True while the player chose to show the room code (hidden by default).</summary>
        public bool CodeVisible { get; private set; }

        /// <summary>True while the right screen shows the leaderboard instead of the players.</summary>
        public bool ShowsLeaderboard { get; private set; }

        /// <summary>Raised when <see cref="CodeVisible"/> changed.</summary>
        public event Action? CodeVisibilityChanged;

        /// <summary>Raised when <see cref="ShowsLeaderboard"/> changed.</summary>
        public event Action? RightScreenChanged;

        public void ToggleCode()
        {
            CodeVisible = !CodeVisible;
            CodeVisibilityChanged?.Invoke();
        }

        /// <summary>Lobby tab (players) or Global tab (leaderboard of the level).</summary>
        public void SetShowsLeaderboard(bool leaderboard)
        {
            if (ShowsLeaderboard != leaderboard)
            {
                ShowsLeaderboard = leaderboard;
                RightScreenChanged?.Invoke();
            }
        }

        /// <summary>Back to the player list (entering the lobby screen).</summary>
        public void ShowPlayers()
        {
            if (ShowsLeaderboard)
            {
                ShowsLeaderboard = false;
                RightScreenChanged?.Invoke();
            }
        }

        /// <summary>A new room starts with the code hidden again.</summary>
        public void HideCode()
        {
            if (CodeVisible)
            {
                CodeVisible = false;
                CodeVisibilityChanged?.Invoke();
            }
        }
    }
}
