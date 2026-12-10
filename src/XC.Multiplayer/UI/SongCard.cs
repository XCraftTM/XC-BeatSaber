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
    /// Info card of the selected song above the lobby title, like the game's level details:
    /// cover, song, artist, mapper and the stats of the chosen difficulty only.
    /// </summary>
    internal sealed class SongCard : INotifyPropertyChanged
    {
        private const float WidthUnits = 92f;
        private const float HeightUnits = 27f;
        private const float GapAboveTitleUnits = 12f;

        private static readonly string[] Bound =
        {
            nameof(Title), nameof(Byline), nameof(DifficultyText), nameof(Length), nameof(Bpm), nameof(Nps), nameof(Njs),
            nameof(Offset), nameof(Notes), nameof(Walls), nameof(Bombs),
        };

        private const string Unknown = "–";

        private readonly ILevelInfoSource _levels;
        private GameObject? _root;
        private string _shownKey = string.Empty;
        private bool _complete;

        [UIComponent("cover")]
        private ImageView _cover = null!;

        public SongCard(ILevelInfoSource levels) => _levels = levels;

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
            if (_cover != null)
            {
                _cover.sprite = null;
                _cover.enabled = false;
            }

            Fill(selection);
            _ = LoadCoverAsync(selection.Level.LevelId, key);
        }

        private void Fill(LevelSelection selection)
        {
            LevelDetails? details = _levels.Get(selection.Level);
            _complete = details != null;
            string songName = TextSanitizer.EscapeRichText(details == null ? selection.SongName : details.SongName);
            string subName = details != null ? TextSanitizer.EscapeRichText(details.SongSubName) : string.Empty;
            Title = string.IsNullOrEmpty(subName) ? songName : $"{songName} <size=70%>{subName}</size>";
            string mappers = TextSanitizer.EscapeRichText(details?.Mappers ?? selection.Mapper);
            string author = TextSanitizer.EscapeRichText(details?.Author ?? selection.SongAuthor);
            Byline = author + (string.IsNullOrEmpty(mappers) ? string.Empty : $"  ·  Mapped by <u>{mappers}</u>");
            string characteristic = selection.Level.Characteristic == "Standard" ? string.Empty : $"{selection.Level.Characteristic} · ";
            DifficultyText = (characteristic + DifficultyName(selection.Level.Difficulty)).ToUpperInvariant();
            SetStats(details);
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

            double safeDuration = double.IsNaN(d.DurationSec) || double.IsInfinity(d.DurationSec) || d.DurationSec < 0 ? 0 : d.DurationSec;
            TimeSpan length = TimeSpan.FromSeconds(safeDuration);
            Length = string.Format(c, "{0}:{1:00}", (int)length.TotalMinutes, length.Seconds);
            Bpm = d.Bpm.ToString("0", c);
            Nps = d.Nps.ToString("0.00", c);
            Njs = d.Njs.ToString("0.#", c);
            Offset = d.Offset.ToString("0.##", c);
            Notes = d.Notes.ToString(c);
            Walls = d.Walls.ToString(c);
            Bombs = d.Bombs.ToString(c);
        }

        private async System.Threading.Tasks.Task LoadCoverAsync(string levelId, string key)
        {
            try
            {
                Sprite? cover = await _levels.GetCoverAsync(levelId);
                if (_shownKey == key && _cover != null)
                {
                    _cover.sprite = cover;
                    _cover.enabled = cover != null;
                }
            }
            catch (Exception)
            {
                // Missing or unreadable cover should never break the lobby card.
            }
        }

        /// <summary>Names as the game shows them.</summary>
        public static string DifficultyName(Difficulty difficulty) => difficulty == Difficulty.ExpertPlus ? "Expert+" : difficulty.ToString();
    }
}
