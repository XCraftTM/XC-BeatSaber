#nullable enable
using System.Threading.Tasks;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Uses the menu's SongPreviewPlayer to play a level's audio at a given position.
    /// </summary>
    /// <remarks>
    /// Verified: 1.40.8. SongPreviewPlayer.CrossfadeTo(clip, volume, startTime, duration, callback);
    /// BeatmapLevel.previewMediaData.GetPreviewAudioClip() returns the full song for custom
    /// levels and the song asset for OST levels.
    /// </remarks>
    internal sealed class LobbyMusic : ILobbyMusic
    {
        private readonly SongPreviewPlayer _previewPlayer;
        private readonly LevelCatalog _catalog;
        private bool _playing;

        public LobbyMusic(SongPreviewPlayer previewPlayer, LevelCatalog catalog)
        {
            _previewPlayer = previewPlayer;
            _catalog = catalog;
        }

        public async Task<bool> PlayAsync(LevelRef level, float positionSec, float volume)
        {
            BeatmapLevel? beatmapLevel = _catalog.Find(level.LevelId);
            if (beatmapLevel == null)
            {
                return false;
            }

            AudioClip? clip = await beatmapLevel.previewMediaData.GetPreviewAudioClip();
            if (clip == null || positionSec >= clip.length)
            {
                return false;
            }

            // The level's own audio offset shifts where song time 0 is in the file.
            float start = Mathf.Clamp(positionSec + beatmapLevel.songTimeOffset, 0f, clip.length - 0.1f);
            _previewPlayer.CrossfadeTo(clip, volume, start, clip.length - start, null);
            _playing = true;
            return true;
        }

        public void Stop()
        {
            if (_playing)
            {
                _playing = false;
                _previewPlayer.CrossfadeToDefault();
            }
        }
    }
}
