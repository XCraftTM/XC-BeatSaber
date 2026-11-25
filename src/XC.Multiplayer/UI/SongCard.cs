#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Compact card of the selected song above the lobby title, laid out like MP+: cover, song,
    /// mapper, the stats of the chosen difficulty, characteristic icon and difficulty.
    /// </summary>
    /// <remarks>
    /// Custom levels have no note/wall/bomb counts in their basic data; they are read from the
    /// difficulty file afterwards (<see cref="ILevelCountsSource"/>), like the game's song browser.
    /// </remarks>
    internal sealed class SongCard : INotifyPropertyChanged
    {
        private const float WidthUnits = 76f;
        private const float HeightUnits = 28f;
        private const float GapAboveTitleUnits = 14f;

        private static readonly string[] Bound =
        {
            nameof(Title), nameof(Byline), nameof(DifficultyText), nameof(Length), nameof(Bpm), nameof(Nps), nameof(Njs),
            nameof(Offset), nameof(Notes), nameof(Walls), nameof(Bombs),
        };

        private const string Unknown = "–";

        private readonly ILevelInfoSource _levels;
        private readonly ILevelCountsSource _counts;
        private GameObject? _root;
        private string _shownKey = string.Empty;
        private bool _complete;

        [UIComponent("cover")]
        private ImageView _cover = null!;

        [UIComponent("characteristic")]
        private ImageView _characteristic = null!;

        public SongCard(ILevelInfoSource levels, ILevelCountsSource counts)
        {
            _levels = levels;
            _counts = counts;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        [UIValue("title")]
        public string Title { get; private set; } = string.Empty;

        [UIValue("byline")]
        public string Byline { get; private set; } = string.Empty;

        [UIValue("difficulty")]
        public string DifficultyText { get; private set; } = string.Empty;

        [UIValue("stat-length")]
        public string Length { get; private set; } = Unknown;

        [UIValue("stat-bpm")]
        public string Bpm { get; private set; } = Unknown;

        [UIValue("stat-nps")]
        public string Nps { get; private set; } = Unknown;

        [UIValue("stat-njs")]
        public string Njs { get; private set; } = Unknown;

        [UIValue("stat-offset")]
        public string Offset { get; private set; } = Unknown;

        [UIValue("stat-notes")]
        public string Notes { get; private set; } = Unknown;

        [UIValue("stat-walls")]
        public string Walls { get; private set; } = Unknown;

        [UIValue("stat-bombs")]
        public string Bombs { get; private set; } = Unknown;

        /// <summary>Builds the card inside <paramref name="lobbyView"/>, above its top edge (over the title bar).</summary>
        public void AttachTo(RectTransform lobbyView)
        {
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("XcSongCard", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(lobbyView, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, GapAboveTitleUnits);
            rect.sizeDelta = new Vector2(WidthUnits, HeightUnits);
            _root.AddComponent<LayoutElement>().ignoreLayout = true;
            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(SongCard).Assembly, "XC.Multiplayer.UI.SongCardView.bsml"), _root, this);
            _root.SetActive(false);
        }

        /// <summary>Shows the selection (or hides the card when nothing is selected).</summary>
        public void Show(LevelSelection? selection, bool visible)
        {
            if (_root == null)
            {
                return;
            }

            _root.SetActive(visible && selection != null);
            if (selection == null)
            {
                _shownKey = string.Empty;
                return;
            }

            string key = $"{selection.Level.LevelId}|{selection.Level.Characteristic}|{selection.Level.Difficulty}";
            if (key == _shownKey)
            {
                // Shown before the map was there (download, sharing): fill in once it is.
                if (!_complete && _levels.Get(selection.Level) != null)
                {
                    Fill(selection);
                    _ = LoadCoverAsync(selection.Level.LevelId, key);
                }

                return;
            }

            _shownKey = key;
            Fill(selection);
            _ = LoadCoverAsync(selection.Level.LevelId, key);
        }

        private void Fill(LevelSelection selection)
        {
            LevelDetails? details = _levels.Get(selection.Level);
            _complete = details != null;
            // Like MP+: song name, then only the mapper (the artist is in the song browser).
            Title = details?.SongName ?? selection.SongName;
            string mappers = details?.Mappers ?? selection.Mapper;
            Byline = string.IsNullOrEmpty(mappers) ? details?.Author ?? selection.SongAuthor : $"Mapped by <u>{mappers}</u>";
            DifficultyText = DifficultyName(selection.Level.Difficulty).ToUpperInvariant();
            SetCharacteristicIcon(details?.CharacteristicIcon);
            SetStats(details);
            if (details != null && !details.HasCounts)
            {
                _ = LoadCountsAsync(selection.Level, details, _shownKey);
            }

            foreach (string property in Bound)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
            }
        }

        private void SetStats(LevelDetails? d)
        {
            var c = CultureInfo.InvariantCulture;
            if (d == null)
            {
                Length = Bpm = Nps = Njs = Offset = Notes = Walls = Bombs = Unknown;   // not downloaded yet
                return;
            }

            TimeSpan length = TimeSpan.FromSeconds(d.DurationSec);
            Length = string.Format(c, "{0}:{1:00}", (int)length.TotalMinutes, length.Seconds);
            Bpm = d.Bpm.ToString("0", c);
            Nps = d.Nps.ToString("0.00", c);
            Njs = d.Njs.ToString("0.#", c);
            Offset = d.Offset.ToString("0.##", c);
            if (!d.HasCounts)
            {
                Nps = Notes = Walls = Bombs = Unknown;   // read from the beatmap file next
                return;
            }

            Nps = d.Nps.ToString("0.00", c);
            Notes = d.Notes.ToString(c);
            Walls = d.Walls.ToString(c);
            Bombs = d.Bombs.ToString(c);
        }

        private async System.Threading.Tasks.Task LoadCountsAsync(LevelRef level, LevelDetails details, string key)
        {
            LevelCounts? counts;
            try
            {
                counts = await _counts.LoadAsync(level);
            }
            catch (Exception)
            {
                return;   // the card keeps "–"; the song itself is unaffected
            }

            if (counts == null || _shownKey != key)
            {
                return;   // another song is shown by now
            }

            details.Notes = counts.Notes;
            details.Walls = counts.Walls;
            details.Bombs = counts.Bombs;
            SetStats(details);
            foreach (string property in new[] { nameof(Nps), nameof(Notes), nameof(Walls), nameof(Bombs) })
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
            }
        }

        private void SetCharacteristicIcon(Sprite? icon)
        {
            if (_characteristic != null)
            {
                _characteristic.sprite = icon;
                _characteristic.enabled = icon != null;
            }
        }

        private async System.Threading.Tasks.Task LoadCoverAsync(string levelId, string key)
        {
            Sprite? cover = await _levels.GetCoverAsync(levelId);
            if (_shownKey == key && _cover != null)
            {
                _cover.sprite = cover;
                _cover.enabled = cover != null;
            }
        }

        /// <summary>Names as the game shows them.</summary>
        public static string DifficultyName(Difficulty difficulty) => difficulty == Difficulty.ExpertPlus ? "Expert+" : difficulty.ToString();
    }
}
