#nullable enable
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using IPA.Utilities;
using SongCore;
using XC.Multiplayer.Game.Abstractions;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Custom level folder + SongCore refresh (SongCore 3.15.3, docs/game-hooks.md H12).</summary>
    internal sealed class SongCoreLibrary : ISongLibrary
    {
        private const int RefreshTimeoutMs = 60_000;

        public string CustomLevelsPath { get; } = Path.Combine(UnityGame.InstallPath, "Beat Saber_Data", "CustomLevels");

        /// <remarks>
        /// SongCore keeps the folder per level id in CustomLevelLoader._loadedBeatmapSaveData
        /// (private, docs/game-hooks.md H12). Verified: 1.40.8 / SongCore 3.15.3.
        /// </remarks>
        public string? FolderOf(string levelId)
        {
            var loaded = FieldAccessor<CustomLevelLoader, System.Collections.Generic.Dictionary<string, CustomLevelLoader.LoadedSaveData>>
                .Get(Loader.CustomLevelLoader, "_loadedBeatmapSaveData");
            return loaded.TryGetValue(levelId, out CustomLevelLoader.LoadedSaveData data) ? data.customLevelFolderInfo.folderPath : null;
        }

        public async Task RefreshAsync()
        {
            var done = new TaskCompletionSource<bool>();
            void OnLoaded(Loader loader, ConcurrentDictionary<string, BeatmapLevel> levels) => done.TrySetResult(true);

            Loader.SongsLoadedEvent += OnLoaded;
            try
            {
                // A partial refresh only scans for new folders, which is all we need.
                Loader.Instance.RefreshSongs(fullRefresh: false);
                if (await Task.WhenAny(done.Task, Task.Delay(RefreshTimeoutMs)) != done.Task)
                {
                    throw new TimeoutException("SongCore did not finish loading songs.");
                }
            }
            finally
            {
                Loader.SongsLoadedEvent -= OnLoaded;
            }
        }
    }
}
